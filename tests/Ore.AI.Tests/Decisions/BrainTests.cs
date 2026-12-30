// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Ore.AI.Decisions;
using Ore.AI.Fleeing;
using Ore.AI.Packs;
using Ore.AI.Tests.Threats;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.AI.Tests.Decisions;

[TestClass]
public sealed partial class BrainTests
{
    private const int TicksPerSecond = 20;
    private const float Leash = 8;

    private static readonly StackId Line = new("orders") { IsLine = true };
    private static readonly NavigationMesh Ground = CreateGround(20);

    // Breaks off, fights, and else follows.
    private static readonly Brain Companion = new([new KeepNear(Leash, 4), new AttackThreat(), new KeepNear(2, 4)]);

    private readonly List<string> _orders = [];
    private readonly List<EntityId> _bodies = [];
    private readonly HashSet<EntityId> _enemies = [];
    private readonly HashSet<EntityId> _wolves = [];
    private readonly Wall _wall = new();
    private NavigationMesh _ground = Ground;
    private bool _mayBeMoved;
    private bool _avoidsNobody;
    private readonly List<(EntityId Observer, DefinitionId Kind)> _provoked = [];
    private readonly HashSet<EntityId> _unreachable = [];
    private readonly HashSet<EntityId> _refused = [];
    private int _dances;
    private int _asks;
    private double _attackLimit = double.PositiveInfinity;
    private bool _wakesOnLeader;
    private bool _beginsNothing;
    private bool _followsWhoStays;
    private bool _failsToDance;
    private bool _standsStill;
    private EntityId _forgiving;
    private EntityId _failing;
    private readonly List<(EntityId Actor, long Tick)> _askTicks = [];
    private Life _life;
    private Awareness _awareness;
    private Brains _brains;
    private ContentReader _reader;
    private RuleSchema _schema;
    private World _world;

    public BrainTests() => Build();

    [MemberNotNull(nameof(_life), nameof(_awareness), nameof(_brains), nameof(_reader), nameof(_schema), nameof(_world))]
    private void Build(float? retrySeconds = null, TurnOptions? turns = null)
    {
        GameSetup setup = new(new MemoryContentFiles());
        RuleSchemaBuilder rules = setup.Rules;
        rules.Turns = turns ?? rules.Turns;
        _life = rules.AddLife(new Full());
        setup.AddHarmBonuses(_life);
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 3,
                BlockedSeconds = 6,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.6f,
                NearGoalSeconds = 1.5f,
            },
            AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
            AvoidanceMaskOf = (_, _) => Call("avoidance mask", _avoidsNobody ? 0 : uint.MaxValue),
            BlockingOf = (_, _) => _mayBeMoved ? BodyBlocking.MayBeMoved : BodyBlocking.KeepsPlace,
        });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = Line, AttackLimit = (_, _) => Call("attack limit", _attackLimit) });
        rules.AddGroups(new GroupOptions());
        rules.AddVolumes(new VolumeOptions());
        Operation<FaceFormation, FormationFaced> face = rules.AddFormations(new FormationOptions());
        setup.AddHiding();
        _awareness = rules.AddAwareness(new AwarenessOptions
        {
            Life = _life,
            CanNotice = (_, one, other) => Call("notice", AreHostile(one, other)),
            GetMemorySeconds = (_, _, _) => Call("memory", 3f),
            GetHarmKind = (_, _) => Call("harm kind", NoticedBy.Harm),
            Alarms = (_, one, other) => Call("alarms", _calls is not null && !AreHostile(one, other)),
            GetThreat = (_, happened) =>
            {
                _provoked.Add((happened.Observer, happened.Kind));
                return Call("threat", happened.Amount);
            },
        });
        setup.AddFacingEnemies(_awareness, face, (_, one, other) => Call("facing", AreHostile(one, other)));
        _brains = setup.AddBrain(new BrainOptions
        {
            Life = _life,
            Awareness = _awareness,
            Orders = orders,
            IsHostile = (_, one, other) => one == _failing ? throw new InvalidOperationException("Whom do they fight?") : Call("hostile", AreHostile(one, other)),
            MakeAttack = (_, _, target) => Call<RuleParameters?>("attack", _unreachable.Contains(target) ? null : new Fight(target)),
            GetTarget = order => Call("target", order is Fight fight ? fight.Target : default),
            GetLeash = (_, pursuit) => _beginsNothing && pursuit.IsBeginning ? 0 : _followsWhoStays && !pursuit.WalksAway ? float.PositiveInfinity : Leash,
            IgnoreSeconds = 3,
            GetIgnoreSeconds = (_, who) => Call("ignore", who == _forgiving ? 0.5f : 3, share: 0.3),
            MayReplace = _calls is null ? null : (_, _) => Call("replace", true),
            GetRetrySeconds = _calls is null ? null : (_, _) => Call("retry", 1f, share: 0.3),
            RetrySeconds = retrySeconds,
        });
        _brains.AddChoice("dance-when-alone", new DanceWhenAloneChoice());
        _brains.AddChoice("count-asks", new CountAsksChoice(this));
        _brains.AddChoice("strike-weakest", new StrikeWeakestChoice(_life));
        rules.AddRule("fight", 1, new FightRule(this), FightForms.Default.Boolean);
        rules.AddRule("dance", 1, new DanceRule(this));
        rules.AddRule("stops", 1, new StopsRule());
        rules.AddRule("threat-change", 1, new ThreatChangeRule(_awareness));
        setup.Facts.AddRole("source");
        setup.Facts.AddRole("target");
        rules.AddRule("gives", 1, new GivesRule(setup.Facts, setup.Commands));
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out _));
        _schema = schema;
        _reader = setup.Content.Reader;
        _world = new World(
            _schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(_ground), avoidance: new DotRecastAvoidance(1f / TicksPerSecond), physics: new(_wall))
        {
            ThrowsOnRuleError = true,
        };
    }

    [TestMethod]
    public void AChaseThatLeadsTooFarEndsAndNobodyIsAttackedOnTheWayBack()
    {
        EntityId leader = CreateAt(0, 0);
        EntityId guard = CreateAt(0, 1, new Sight(30), Companion, new Guard(leader));
        EntityId runner = CreateEnemy(0, 5);
        _world.Attach(runner, new MoveTo(new Walk(At(0, 18), 5)));
        Run(3, guard);
        AssertOrders("Fight 2", "MoveTo");
        // Somebody else comes up while the guard is on the way.
        _ = CreateEnemy(3, 5);
        Run(0.5f, guard);
        AssertOrders();
        Run(3, guard);
        AssertOrders("Fight 3");
        Assert.IsLessThan(Leash, Vector3.Distance(PositionOf(leader), PositionOf(guard)));
    }

    [TestMethod]
    public void ManyWhoComeBackTogetherLookAndDecideInTurns()
    {
        Build(turns: new TurnOptions { Least = 3 });
        EntityId[] all = [.. Enumerable.Range(0, 10).Select(index => CreateAt(index, 0, new Sight(30) { Period = 30 }, new Brain([new CountAsks()]) { Period = 30 }))];
        Array.ForEach(all, one => _world.Leave(one));
        _world.Step();
        EntityId enemy = CreateEnemy(0, 5);
        _askTicks.Clear();
        Array.ForEach(all, one => _world.Return(one));
        _world.Step();
        Assert.HasCount(3, _askTicks);
        Assert.AreEqual(3, all.Count(one => _awareness.TryGetKnown(_world.View, one, enemy, out _)));

        Run(0.4f, all[0]);
        Assert.IsTrue(all.All(one => _askTicks.Exists(ask => ask.Actor == one)));
        Assert.IsTrue(all.All(one => _awareness.TryGetKnown(_world.View, one, enemy, out _)));
    }

    [TestMethod]
    public void ManyWhoAreMadeTogetherLookAndDecideAtOnceInTurnsAndSpreadTheirLaterLooks()
    {
        Build(turns: new TurnOptions { Least = 3 });
        EntityId enemy = CreateEnemy(0, 5);
        EntityId[] all = [.. Enumerable.Range(0, 10).Select(index => CreateAt(index, 0, new Sight(30) { Period = 10, FirstAfter = 0 }, new Brain([new CountAsks()]) { Period = 30 }))];
        _world.Step();
        Assert.AreEqual(3, all.Count(one => Knows(one, enemy)));
        Assert.HasCount(3, _askTicks);
        Run(0.4f, all[0]);
        Assert.IsTrue(all.All(one => Knows(one, enemy) && _askTicks.Exists(ask => ask.Actor == one)));

        EntityId late = CreateEnemy(3, 5);
        HashSet<int> counts = [];
        for (int step = 0; step < 10 * TicksPerSecond; step++)
        {
            _world.Step();
            counts.Add(all.Count(one => Knows(one, late)));
        }
        Assert.Contains(10, counts);
        // In turns of three they would be done in four steps.
        Assert.IsGreaterThan(5, counts.Count);

        bool Knows(EntityId one, EntityId other) => _awareness.TryGetKnown(_world.View, one, other, out _);
    }

    [TestMethod]
    public void ALeashOfNothingForNewAttacksLetsTheOneUnderWayGoOn()
    {
        EntityId leader = CreateAt(0, 0);
        EntityId guard = CreateAt(0, 1, new Sight(30), Companion, new Guard(leader));
        EntityId enemy = CreateEnemy(0, 5);
        _ = CreateEnemy(3, 5);
        Run(0.5f, guard);
        AssertOrders("Fight 2");
        _beginsNothing = true;
        Run(2, guard);
        AssertOrders();
        _world.Request(_life.Kill, new Kill(enemy));
        Run(1, guard);
        Assert.DoesNotContain("Fight 3", _orders);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "the order ends by itself")]
    [DataRow(true, DisplayName = "the brain ends the order")]
    public void AnEnemyWhoHidesIsLeftAndIsAttackedAgainAsSoonAsTheyAreShown(bool standsStill)
    {
        _standsStill = standsStill;
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat()]));
        EntityId near = CreateEnemy(0, 4);
        EntityId far = CreateEnemy(7, 0);
        Run(1, actor);
        AssertOrders("Fight 1");
        _world.Attach(near, new Hidden { Targetable = false });
        Run(0.6f, actor);
        Assert.AreEqual("Fight 2", _orders[^1]);
        _world.Attach(far, new Hidden { Targetable = false });
        Run(0.6f, actor);
        Assert.AreEqual("none", _orders[^1]);
        _world.Attach(near, new Show());
        Run(0.6f, actor);
        Assert.AreEqual("Fight 1", _orders[^1]);
    }

    [TestMethod]
    public void AnEnemyAtTheLimitMakesNobodyTurnBackAndForth()
    {
        EntityId leader = CreateAt(0, 0);
        EntityId guard = CreateAt(0, 1, new Sight(30), Companion, new Guard(leader));
        EntityId enemy = CreateEnemy(0, Leash + 0.05f);
        for (int i = 0; i < 20; i++)
        {
            Run(0.5f, guard);
            _world.PutBodies([new(enemy, At(0, Leash + (i % 2 == 0 ? -0.05f : 0.05f)))]);
        }
        AssertOrders("Fight 2");
    }

    [TestMethod]
    public void AGuardGoesForWhoeverHarmsTheOtherUnseenAndGuardsUntilTheyFall()
    {
        EntityId leader = CreateAt(0, 0);
        EntityId guard = CreateAt(0, 1, new Sight(3), Companion, new Guard(leader));
        EntityId archer = CreateEnemy(0, 7);
        Run(1, guard);
        AssertOrders();
        _world.Request(_life.Strike, new Strike(leader, archer, new BlowNumbers([new HarmRange(default, 5, 5)])));
        Run(0.1f, guard);
        AssertOrders("Fight 2");

        _world.Request(_life.Kill, new Kill(leader));
        Run(0.1f, guard);
        Assert.IsFalse(Has<Guard>(guard));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoeverHelpsWithASingleBlowFightsOnAfterItOnlyIfTheTargetIsKept(bool keeps)
    {
        EntityId leader = CreateAt(0, 0);
        EntityId guard = CreateAt(0, 1, new Sight(30), new Brain([new AttackThreat { OnlyAttackers = true, KeepsTarget = keeps }]), new Guard(leader));
        EntityId enemy = CreateEnemy(0, 7);
        Run(1, guard);
        AssertOrders();
        EntityId blow = _world.Attach(leader, new Fight(enemy));
        Run(0.6f, guard);
        AssertOrders("Fight 2");
        _world.End(blow);
        _world.Attach(enemy, new MoveTo(new Walk(At(0, 2), 1)));
        // The guard's own order goes on until it ends, as the use of an ability does after each blow.
        List<EntityId> own = [];
        _world.View.FindStack(guard, Line, own);
        _world.End(own.Single());
        Run(3, guard);
        AssertOrders(keeps ? [] : ["none"]);
    }

    [TestMethod]
    public void AfterAFightTheGuardLooksAroundAndThenGoesBack()
    {
        EntityId group = CreateGroup();
        _ = CreateAt(0, 0, new Member(group));
        EntityId guard = CreateAt(0, -2, new Sight(30), Companion, new Member(group));
        EntityId one = CreateEnemy(0, 4);
        EntityId two = CreateEnemy(0, 6);
        Run(2, guard);
        AssertOrders("Fight 2");
        // By somebody else's hand.
        _world.Request(_life.Kill, new Kill(one));
        Run(0.2f, guard);
        Assert.AreEqual("Fight 3", _orders[^1]);
        _world.Request(_life.Kill, new Kill(two));
        Run(0.2f, guard);
        Assert.AreEqual("KeepPlace", _orders[^1]);
        Run(4, guard);
        Assert.AreEqual("none", _orders[^1]);
        Assert.IsTrue(_world.View.TryGetFormationPlace(guard, out NavigationPlace place));
        Assert.AreEqual(0, Vector3.Distance(place.Position, PositionOf(guard)), 0.6f);
    }

    [TestMethod]
    public void AFormationFacesWhoeverThreatensTheLeaderOrElseTheNearest()
    {
        EntityId group = CreateGroup(new FacesEnemy());
        EntityId leader = CreateAt(0, 0, new Sight(1), new Member(group));
        EntityId guard = CreateAt(0, -2, new Sight(30), new Member(group));
        _ = CreateEnemy(-5, 0);
        EntityId far = CreateEnemy(8, 0);
        Run(1.5f, guard);
        AssertPlace(guard, 2, 0);

        // The leader does not see so far, and knows only who has struck them.
        _world.Request(_life.Harm, new Harm(leader, 20) { Source = far });
        Run(1.2f, guard);
        AssertPlace(guard, -2, 0);

        // Nobody has struck the next one, for whom the first enemy is the nearest. It is told at once.
        _world.SetLeader(new SetLeader(group, guard));
        Run(0.1f, guard);
        Vector3 way = Vector3.Normalize(new Vector3(-5, 0, 2)) * -2;
        AssertPlace(leader, way.X, way.Z - 2);
    }

    [TestMethod]
    public void AFormationTurnsOnlyToAnEnemyWhoIsClearlyNearer()
    {
        EntityId group = CreateGroup(new FacesEnemy());
        CreateAt(0, 0, new Sight(30), new Member(group));
        EntityId guard = CreateAt(0, -2, new Member(group));
        _ = CreateEnemy(10, 0);
        Run(1.5f, guard);
        AssertPlace(guard, -2, 0);
        _ = CreateEnemy(0, 8);
        Run(1.5f, guard);
        AssertPlace(guard, -2, 0);
        _ = CreateEnemy(0, 6);
        Run(1.5f, guard);
        AssertPlace(guard, 0, -2);
    }

    private void AssertPlace(EntityId who, float x, float z)
    {
        Assert.IsTrue(_world.View.TryGetFormationPlace(who, out NavigationPlace place));
        Assert.AreEqual(0, Vector3.Distance(new(x, 0, z), place.Position), 0.2f, place.Position.ToString());
    }

    [TestMethod]
    [DataRow(false, DisplayName = "near whom they guard")]
    [DataRow(true, DisplayName = "to their place in the formation")]
    public void WhoeverGoesBackWithPrecedenceIsNotHeldUpByAFriendInANarrowWay(bool isInFormation)
    {
        _ground = CreateGround(1, 20);
        _mayBeMoved = true;
        Build();
        EntityId group = CreateGroup();
        EntityId leader = CreateAt(0, 8, new Member(group));
        RuleParameters belongs = isInFormation ? new Member(group) : new Guard(leader);
        EntityId follower = CreateAt(0, -2, new Brain([new KeepNear(2, 4) { Precedence = 1 }]), belongs);
        _ = CreateAt(0, 3);
        Run(3.5f, follower);
        AssertOrders(isInFormation ? "KeepPlace" : "MoveTo", "none");
    }

    [TestMethod]
    public void AnOrderOfSomebodyElseIsLeftAloneAndTheReportSaysSo()
    {
        EntityId leader = CreateAt(0, 0);
        EntityId guard = CreateAt(0, 1, new Sight(30), Companion, new Guard(leader));
        _ = CreateEnemy(0, 5);
        Run(1, guard);
        AssertOrders("Fight 2");
        _world.Attach(guard, new MoveTo(new Walk(At(5, 0), 4)));
        Run(0.5f, guard);
        AssertOrders("MoveTo");
        BrainReport report = _brains.Explain(_world.View, guard)!;
        Assert.IsFalse(report.IsOwn);
        Assert.IsInstanceOfType<MoveTo>(report.Present);
        Assert.AreSequenceEqual(
            ["KeepNear: ", "AttackThreat: Fight"],
            report.Answers.Select(answer => $"{answer.Choice.GetType().Name}: {answer.Order?.GetType().Name}"));
        Run(3, guard);
        AssertOrders("none", "Fight 2");
    }

    [TestMethod]
    public void TheReportNamesNobodyWhomTheNextDecisionLetsGo()
    {
        EntityId actor = CreateAt(0, 1, new Sight(30), new Brain([new AttackThreat()]), new Guard(CreateAt(0, 0)));
        _ = CreateEnemy(0, 4);
        Run(1, actor);
        AssertOrders("Fight 2");
        _world.PutBodies([new(actor, At(0, -Leash - 4))]);
        _world.Step();
        BrainReport report = _brains.Explain(_world.View, actor)!;
        Assert.IsInstanceOfType<Fight>(report.Present);
        Assert.IsNull(Assert.ContainsSingle(report.Answers).Order);
        Run(0.6f, actor);
        AssertOrders("none");
    }

    [TestMethod]
    public void WhoeverFightsComesWhenTheirPartyGathersAndFightsAgainAfterIt()
    {
        EntityId leader = CreateAt(0, 0);
        EntityId guard = CreateAt(0, 1, new Sight(30), Companion, new Guard(leader));
        _ = CreateEnemy(0, 5);
        Run(1, guard);
        AssertOrders("Fight 2");
        EntityId gathers = _world.Attach(guard, new Gather(At(5, 0), 4));
        Run(4, guard);
        AssertOrders("Gather");
        Assert.AreEqual(0, Vector3.Distance(At(5, 0).Position, PositionOf(guard)), 0.2f);

        _world.End(gathers);
        Run(1, guard);
        Assert.AreEqual("Fight 2", _orders[^1]);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void ABrainOfAHigherPriorityCountsWhileItIsThereAndTheOtherComesBack(int priority)
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat()]));
        CreateEnemy(0, 15);
        Run(1, actor);
        AssertOrders("Fight 1");

        EntityId other = _world.Attach(actor, new Brain([new DanceWhenAlone(0.1f)]) { Priority = priority });
        Run(1, actor);
        AssertOrders("none", "Dance");
        Assert.AreEqual(priority, _brains.Explain(_world.View, actor)!.Brain.Priority);
        Assert.IsInstanceOfType<DanceWhenAlone>(_brains.Explain(_world.View, actor)!.Brain.Choices[0]);

        _world.End(other);
        Run(1, actor);
        AssertOrders(priority > 0 ? "Fight 1" : "none");
    }

    [TestMethod]
    public void ABrainOfALowerPriorityLeavesTheOrderAloneUntilTheOtherEnds()
    {
        EntityId actor = CreateAt(0, 0, new Sight(30));
        EntityId stronger = _world.Attach(actor, new Brain([new AttackThreat()]) { Priority = 1 });
        CreateEnemy(0, 15);
        Run(1, actor);
        AssertOrders("Fight 1");

        _world.Attach(actor, new Brain([new DanceWhenAlone(0.1f)]));
        Run(1, actor);
        AssertOrders();
        Assert.AreEqual(1, _brains.Explain(_world.View, actor)!.Brain.Priority);

        _world.End(stronger);
        Run(1, actor);
        AssertOrders("none", "Dance");
    }

    [TestMethod]
    public void TwoWhoFleeIntoACornerDoNotRunToTheSamePlace()
    {
        Brain coward = new([new Flee(new FleeSettings { Distance = 6, LeastDistance = 1, SafeDistance = 5 }, 5, 8)]);
        EntityId one = CreateAt(17, 17, new Sight(30), coward);
        EntityId other = CreateAt(17, 16, new Sight(30), coward);
        _ = CreateEnemy(13, 13);
        Run(6, one);
        Assert.Contains("MoveTo", _orders);
        Assert.IsGreaterThan(0.8f, Vector3.Distance(PositionOf(one), PositionOf(other)));
        Assert.IsGreaterThan(5, Vector3.Distance(PositionOf(one), At(13, 13).Position));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ACompanionAnswersBlowsAndGoesWithTheLeaderAgainstWhoeverStruckLongAgoOrNever(bool assists)
    {
        EntityId leader = CreateAt(0, 0);
        EntityId companion = CreateAt(0, 1, new Sight(30), new Guard(leader), ReadBrain($$"""
            { "choice": "ai:attack-threat", "assists": {{(assists ? "true" : "false")}}, "only": "attacked_by_leader or seconds_since_threat < 1" }
            """));
        EntityId early = CreateEnemy(0, 5);
        EntityId late = CreateEnemy(5, 0);
        EntityId never = CreateEnemy(-5, 0);
        _world.Request(_life.Harm, new Harm(companion, 1) { Source = early });
        Run(1.5f, companion);
        AssertOrders("Fight 2");
        _world.Request(_life.Harm, new Harm(companion, 20) { Source = late });
        Run(1.5f, companion);
        AssertOrders("Fight 3");
        _world.Remove(late);
        Run(1, companion);
        AssertOrders("none");
        EntityId order = _world.Attach(leader, new Fight(early));
        Run(1, companion);
        AssertOrders("Fight 2");
        _world.End(order);
        _world.Attach(leader, new Fight(never));
        Run(1, companion);
        AssertOrders("Fight 4");
    }

    private Brain ReadBrain(string choice) => _reader.Read<Brain>(JsonDocument.Parse($$"""{ "choices": [{{choice}}] }""").RootElement, "brain");

    private double ThreatOf(EntityId actor, EntityId other) => _awareness.TryGetKnown(_world.View, actor, other, out KnownOther known) ? known.Threat : -1;

    [TestMethod]
    [DataRow(0f)]
    [DataRow(1f)]
    public void ThoseWhoAreStruckTogetherReactTogetherOnlyWithoutASpread(float spread)
    {
        Brain brain = new([new AttackThreat { OnlyAttackers = true }]) { Period = 100, ReactionSeconds = 0.25f, ReactionSpreadSeconds = spread };
        EntityId[] actors = [.. Enumerable.Range(-3, 6).Select(x => CreateAt(x, 0, new Sight(30), brain))];
        EntityId enemy = CreateEnemy(0, 8);
        Run(2, actors[0]);
        Dictionary<EntityId, int> reacted = [];
        for (int tick = 0; tick < 30; tick++)
        {
            foreach (EntityId actor in actors)
            {
                _world.Request(_life.Harm, new Harm(actor, 1) { Source = enemy });
            }
            Run(1f / TicksPerSecond, actors[0]);
            foreach (EntityId actor in actors.Where(Has<Fight>))
            {
                reacted.TryAdd(actor, tick);
            }
        }
        Assert.HasCount(actors.Length, reacted);
        Assert.AreEqual(spread > 0, reacted.Values.Distinct().Count() > 1, string.Join(' ', reacted.Values));
        Assert.IsTrue(reacted.Values.All(tick => tick >= 5 && tick <= 5 + (spread * TicksPerSecond)), string.Join(' ', reacted.Values));
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(1f)]
    public void ThoseWhoseTargetFallsTurnToTheNextTogetherOnlyWithoutASpread(float spread)
    {
        Brain brain = new([new AttackThreat()]) { Period = 100, ReactionSeconds = 0.5f, ReactionSpreadSeconds = spread };
        EntityId[] actors = [.. Enumerable.Range(-3, 6).Select(x => CreateAt(x, 0, new Sight(30), brain))];
        EntityId first = CreateEnemy(0, 5);
        EntityId second = CreateEnemy(0, 12);
        Run(3, actors[0]);
        Assert.IsTrue(actors.All(actor => OrderOf(actor) == first));

        _world.Request(_life.Kill, new Kill(first));
        Dictionary<EntityId, int> turned = [];
        for (int tick = 0; tick < 30; tick++)
        {
            Run(1f / TicksPerSecond, actors[0]);
            foreach (EntityId actor in actors.Where(actor => OrderOf(actor) == second))
            {
                turned.TryAdd(actor, tick);
            }
        }
        Assert.HasCount(actors.Length, turned);
        Assert.AreEqual(spread > 0, turned.Values.Distinct().Count() > 1, string.Join(' ', turned.Values));
        Assert.IsTrue(turned.Values.All(tick => tick <= 1 + (spread * TicksPerSecond)), string.Join(' ', turned.Values));

        List<EntityId> rules = [];
        foreach (EntityId actor in actors)
        {
            _world.View.FindStack(actor, Line, rules);
            _world.End(rules[0]);
            rules.Clear();
        }
        Run(2f / TicksPerSecond, actors[0]);
        Assert.IsTrue(actors.All(actor => OrderOf(actor) == second));

        EntityId OrderOf(EntityId actor)
        {
            List<EntityId> orders = [];
            _world.View.FindStack(actor, Line, orders);
            return orders.Count > 0 && _world.View.GetParameters(orders[0]) is Fight fight ? fight.Target : default;
        }
    }

    // As in ai-brain.md: 12 m beyond the 3 m that are free, at 0.015 s a metre and 20 steps a second, are 4 steps, and 3 m are 1.
    [TestMethod]
    [DataRow(new[] { 0f }, 1, 4, DisplayName = "one friend")]
    [DataRow(new[] { 0f }, 1000, 4, DisplayName = "one who dies of it")]
    [DataRow(new[] { 0f, -9 }, 1, 1, DisplayName = "several, of whom the nearest counts")]
    public void NewsOfAFriendReachesThoseFartherFromThemLaterAndWhoeverIsStruckAtOnce(float[] struckAt, int harm, int steps)
    {
        const string Delay = """{ "freeMeters": 3, "secondsPerMeter": 0.015, "mostSeconds": 0.25 }""";
        Brain delays = _reader.Read<Brain>(JsonDocument.Parse($$"""{ "choices": [{ "choice": "count-asks" }], "period": 1000, "newsDelay": {{Delay}} }""").RootElement, "brain");
        Member member = new(CreateGroup(new SharedAwareness(1)));
        EntityId[] struck = [.. struckAt.Select(z => CreateAt(0, z, new Sight(1), delays, member))];
        EntityId near = CreateAt(2, 0, new Sight(1), delays, member);
        EntityId far = CreateAt(0, -15, new Sight(1), delays, member);
        EntityId prompt = CreateAt(1, -15, new Sight(1), delays with { NewsDelay = null }, member);
        EntityId archer = CreateEnemy(0, 18);
        Run(0.5f, near);
        _askTicks.Clear();
        Array.ForEach(struck, one => _world.Request(_life.Harm, new Harm(one, harm) { Source = archer }));
        Run(0.5f, near);

        long first = _askTicks.Min(static ask => ask.Tick);
        Assert.IsTrue(struck.All(one => harm > 1 ? !_askTicks.Exists(ask => ask.Actor == one) : StepsUntil(one) == 0));
        Assert.AreEqual((0, 0, steps), (StepsUntil(near), StepsUntil(prompt), StepsUntil(far)));

        long StepsUntil(EntityId who) => _askTicks.First(ask => ask.Actor == who).Tick - first;
    }

    [TestMethod]
    public void MoreNewsHastensNobodyWhoWaitsButABlowOnThemselvesDoes()
    {
        Brain brain = new([new CountAsks()]) { Period = 1000, ReactionSpreadSeconds = 0.5f, NewsDelay = new() { SecondsPerMeter = 0.1f, MostSeconds = 2, SpreadSeconds = 0.5f } };
        int[] once = StepsUntilEachDecides((step, friend, _) => step == 0 ? [friend] : []);
        Assert.IsTrue(once.All(static steps => steps is >= 24 and <= 45), string.Join(' ', once));
        Assert.IsGreaterThan(1, once.Distinct().Count());
        Assert.AreSequenceEqual(once, StepsUntilEachDecides((_, friend, _) => [friend]));
        int[] struck = StepsUntilEachDecides((step, friend, actors) => step == 0 ? [friend] : step == 5 ? actors : []);
        Assert.IsTrue(struck.All(static steps => steps is >= 5 and <= 15), string.Join(' ', struck));

        // In a world of its own each time, so that all runs draw the same.
        int[] StepsUntilEachDecides(Func<int, EntityId, EntityId[], EntityId[]> strikes)
        {
            Build();
            Member member = new(CreateGroup(new SharedAwareness(1)));
            EntityId friend = CreateAt(0, 0, new Sight(1), member);
            EntityId[] actors = [.. Enumerable.Range(-3, 6).Select(x => CreateAt(x, -15, new Sight(1), brain, member))];
            EntityId archer = CreateEnemy(0, 18);
            Run(0.5f, friend);
            _askTicks.Clear();
            int[] steps = [.. actors.Select(static _ => -1)];
            for (int step = 0; step < 50; step++)
            {
                Array.ForEach(strikes(step, friend, actors), one => _world.Request(_life.Harm, new Harm(one, 0.1) { Source = archer }));
                Run(1f / TicksPerSecond, friend);
                for (int index = 0; index < actors.Length; index++)
                {
                    steps[index] = steps[index] < 0 && _askTicks.Exists(ask => ask.Actor == actors[index]) ? step : steps[index];
                }
            }
            return steps;
        }
    }

    [TestMethod]
    public void WhoeverSeesAnEnemyByThemselvesReactsAsSoonFromAfar()
    {
        Brain brain = new([new CountAsks()]) { Period = 1000, NewsDelay = new() };
        EntityId[] actors = [CreateAt(0, 2, new Sight(30, Period: 0.05f), brain), CreateAt(0, 15, new Sight(30, Period: 0.05f), brain)];
        Run(0.5f, actors[0]);
        _askTicks.Clear();
        _ = CreateEnemy(0, 0);
        Run(1, actors[0]);
        Assert.AreEqual(_askTicks.First(ask => ask.Actor == actors[0]).Tick, _askTicks.First(ask => ask.Actor == actors[1]).Tick);
    }

    [TestMethod]
    public void WhoeverFindsTheWayBlockedByAnotherEnemyFleesElsewhere()
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new Flee(new FleeSettings { Distance = 10, LeastDistance = 1, SafeDistance = 5 }, 5, 8)]));
        _ = CreateEnemy(0, -3);
        for (int step = 0; step < 22 && _orders.Count == 0; step++)
        {
            Run(0.05f, actor);
        }
        AssertOrders("MoveTo");
        EntityId other = CreateEnemy(0, 7);
        float nearest = float.PositiveInfinity;
        for (int step = 0; step < 30; step++)
        {
            Run(0.05f, actor);
            nearest = Math.Min(nearest, Vector3.Distance(PositionOf(actor), PositionOf(other)));
        }
        Assert.IsGreaterThan(2, nearest);
    }

    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(true, 6)]
    public void WhoeverFleesRunsToWhereSomebodyLiesDeadButNotToWhereSomebodyStands(bool isDead, float straight)
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new Flee(new FleeSettings { Distance = 6, LeastDistance = 1, SafeDistance = 5 }, 5, 8)]));
        EntityId other = CreateAt(0, 6);
        if (isDead)
        {
            _world.Request(_life.Kill, new Kill(other));
        }
        _ = CreateEnemy(0, -3);
        Run(1.5f, actor);
        List<EntityId> rules = [];
        _world.View.FindRules(actor, rules);
        Vector3 goal = rules.Select(_world.View.GetParameters).OfType<MoveTo>().First().Walk.Goals[0].Position;
        Assert.AreEqual(straight > 0, Vector3.Distance(goal, At(0, 6).Position) < 0.5f, $"{goal}");
    }

    [TestMethod]
    public void WhoeverIsToGuardSomebodyElseLeavesTheirWayIntoTheFormation()
    {
        EntityId group = CreateGroup();
        _ = CreateAt(0, 15, new Member(group));
        EntityId guarded = CreateAt(15, -10);
        EntityId guard = CreateAt(0, -10, new Sight(30), Companion, new Member(group));
        Run(0.5f, guard);
        AssertOrders("KeepPlace");
        _world.Attach(guard, new Guard(guarded));
        Run(0.6f, guard);
        AssertOrders("MoveTo");
    }

    [TestMethod]
    public void NobodyGuardsSomebodyWhoIsRemoved()
    {
        EntityId guarded = CreateAt(3, 0);
        EntityId guard = CreateAt(0, 0, new Sight(30), Companion, new Guard(guarded));
        Run(0.2f, guard);
        _world.Remove(guarded);
        Run(0.1f, guard);
        List<EntityId> guards = [];
        _world.View.FindRules<Guard>(guards);
        Assert.IsEmpty(guards);
    }

    [TestMethod]
    public void AListFromContentWithAChoiceOfTheGameDecides()
    {
        const string Json = """
            { "choices": [ { "choice": "dance-when-alone", "distance": 5 }, { "choice": "ai:follow-orders-only" } ], "period": 0.25 }
            """;
        Brain brain = _reader.Read<Brain>(JsonDocument.Parse(Encoding.UTF8.GetBytes(Json)).RootElement, "brain");
        Assert.AreEqual(new Brain([new DanceWhenAlone(5), new FollowOrdersOnly()]) { Period = 0.25f }, brain);
        EntityId actor = CreateAt(0, 0, brain);
        Run(1, actor);
        AssertOrders("Dance");
        BrainReport report = _brains.Explain(_world.View, actor)!;
        Assert.IsTrue(report.IsOwn);
    }

    private static NavigationPlace At(float x, float z) => new(new(x, 0, z));

    private static NavigationMesh CreateGround(float half, float? halfLength = null)
    {
        float length = halfLength ?? half;
        NavigationGeometry geometry = new()
        {
            Vertices = [new(-half, 0, -length), new(-half, 0, length), new(half, 0, length), new(half, 0, -length)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1u, 1u],
        };
        return NavigationMesh.Build(geometry, new NavigationMeshSettings());
    }

    private bool AreHostile(EntityId one, EntityId other) => SideOf(one) != SideOf(other);

    private int SideOf(EntityId who) => _enemies.Contains(who) ? 1 : _wolves.Contains(who) ? 2 : 0;

    private EntityId CreateGroup(params RuleParameters[] rules)
    {
        Formation formation = new([new FormationPlace(0, 2)]);
        return _world.Create(new NewEntity { IsGroup = true, Rules = [formation, .. rules] });
    }

    private EntityId CreateEnemy(float x, float z)
    {
        EntityId enemy = CreateAt(x, z);
        _enemies.Add(enemy);
        return enemy;
    }

    private EntityId CreateAt(float x, float z, params RuleParameters[] rules)
    {
        EntityId body = _world.Create(new NewEntity
        {
            States = [_life.WithFull()],
            Body = new CylinderShape(0.4f, 1.8f),
            Place = At(x, z),
            Rules = rules,
        });
        _world.Land();
        _bodies.Add(body);
        return body;
    }

    private Vector3 PositionOf(EntityId body) => _world.View.GetPlace(body).Position;

    private bool Has<TParameters>(EntityId owner)
    {
        List<EntityId> rules = [];
        _world.View.FindRules(owner, rules);
        return rules.Exists(rule => _world.View.GetParameters(rule) is TParameters);
    }

    // Notes each change of the orders of one actor, and saves and loads after each step.
    private void Run(float seconds, EntityId actor)
    {
        for (int step = 0; step < MathF.Round(seconds * TicksPerSecond); step++)
        {
            _world.Step();
            List<EntityId> line = [];
            _world.View.FindStack(actor, Line, line);
            RuleParameters? order = line.Count > 0 ? _world.View.GetParameters(line[0]) : null;
            string name = order is Fight fight ? $"Fight {_bodies.IndexOf(fight.Target)}" : order?.GetType().Name ?? "none";
            if (name != (_orders.Count > 0 ? _orders[^1] : _last))
            {
                _orders.Add(name);
            }
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            using MemoryStream json = new();
            using (Utf8JsonWriter writer = new(json))
            {
                snapshot.Write(writer);
            }
            _world = World.Load(
                _schema, json.ToArray(), navigator: new DotRecastNavigator(_ground), avoidance: new DotRecastAvoidance(1f / TicksPerSecond), physics: new(_wall));
            _world.ThrowsOnRuleError = true;
        }
    }

    private string _last = "none";

    private void AssertOrders(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _orders);
        _last = _orders.Count > 0 ? _orders[^1] : _last;
        _orders.Clear();
    }
}
