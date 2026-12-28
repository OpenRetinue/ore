// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.AI.Decisions;
using Ore.AI.Moods;
using Ore.AI.Packs;
using Ore.AI.Threats;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Stances;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.AI.Tests.Decisions;

/// <summary>Brains that choose among the abilities that they know.</summary>
[TestClass]
public sealed partial class AbilityChoiceTests
{
    private const string Blow = """
        "id": "blow", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.8, "recovery": 0.3, "repeats": true, "cooldown": { "seconds": 1 },
        "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }]
        """;

    private const string Jab = """
        "id": "jab", "targets": "enemy", "range": { "most": 1 }, "windUp": 0.4, "recovery": 0.4, "repeats": true, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }]
        """;

    private const string Bolt = """
        "id": "bolt", "targets": "enemy", "range": { "most": 8 }, "windUp": 0.3, "recovery": 0.2, "cooldown": { "seconds": 3 }, "harmEnds": true,
        "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 1 }] } }]
        """;

    private const string Blast = """
        "id": "blast", "targets": "point", "range": { "most": 12 }, "windUp": 0.2, "cooldown": { "seconds": 60 }, "ai": { "reaches": 2 },
        "do": [{ "area": { "sphere": 2, "counts": "enemy", "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 1 }] } }] } }]
        """;

    private const string Heal = """
        "id": "heal", "targets": ["self", "friend"], "range": { "most": 8 }, "cooldown": { "seconds": 1 }, "marks": ["heal"],
        "ai": { "if": "target.life_share < 0.8", "weight": "1 - target.life_share" }, "do": [{ "attach": { "rule": "note" }, "to": "target" }]
        """;

    private const string Courage = """
        "id": "courage", "targets": "self", "leaves": { "attach": { "rule": "note" }, "to": "user", "isToggle": true }
        """;

    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices = [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1, 1],
        },
        new NavigationMeshSettings());

    private sealed record Note : RuleParameters;

    private sealed class NoteRule : Rule<Note>;

    private sealed record Changes(string Attack, bool IsSaid) : RuleParameters;

    private sealed class ChangesRule(Func<Abilities> getAbilities) : Rule<Changes>, IReactTo<Attached>
    {
        private readonly Func<Abilities> _getAbilities = getAbilities;

        public void React(RuleContext rule, in Attached happened)
        {
            if (Parameters(rule).IsSaid)
            {
                _getAbilities().StopRepeating(rule, rule.Owner);
            }
        }
    }

    private sealed record Spares(EntityId Who) : RuleParameters;

    private sealed class SparesRule : Rule<Spares>, IRefuse<Attach>
    {
        public Refusal? Refuse(RuleAnswer rule, in Attach request, Role role) =>
            request.Parameters is UseAbility use && use.Target.Who == Parameters(rule).Who ? new Refusal("they are spared") : null;
    }

    private sealed record Menace(EntityId Other) : RuleParameters;

    private sealed class MenaceRule(Func<Awareness> awareness) : Rule<Menace>, IReactTo<Attached>
    {
        private readonly Func<Awareness> _awareness = awareness;

        public void React(RuleContext rule, in Attached happened) => _awareness().ChangeThreat(rule, rule.Owner, Parameters(rule).Other, added: 60);
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly HashSet<EntityId> _enemies = [];
    private readonly HashSet<EntityId> _breakable = [];
    private readonly List<(string Ability, AbilityTarget Target)> _used = [];
    private readonly List<EndReason> _ended = [];
    private Life _life = null!;
    private Func<WorldView, EntityId, bool>? _mayReplace;
    private Func<WorldView, EntityId, bool>? _mayWait;
    private bool _finishesAbilities = true;
    private Abilities _abilities = null!;
    private ActorOrders _orders = null!;
    private RuleSchema _schema = null!;
    private Brains _brains = null!;
    private Awareness _awareness = null!;
    private ContentReader _reader = null!;
    private FactNames _names = null!;
    private World _world = null!;

    [TestMethod]
    public void EachThatIsReadyHasItsTurnAndTheNextBlowWaitsInItsPlace()
    {
        Start(Blow, Bolt);
        EntityId user = Create(0, "blow", "bolt");
        EntityId enemy = CreateEnemy(6);
        Run(20);
        int blows = _used.Count(static use => use.Ability == "blow");
        int bolts = _used.Count(static use => use.Ability == "bolt");
        Assert.IsTrue(blows is >= 9 and <= 18 && bolts is >= 3 and <= 7, $"{blows} blows and {bolts} bolts");
        // Nobody changes their mind in the wind-up.
        Assert.IsTrue(_ended.TrueForAll(static reason => reason == EndReason.Finished));
        Assert.AreEqual(1.8f, Vector3.Distance(_world.View.GetPlace(user).Position, _world.View.GetPlace(enemy).Position), 0.3f);
    }

    [TestMethod]
    public void BlowThatIsReadyAgainAtItsEndLeavesRoomForTheOthers()
    {
        Start($"{Blow}, \"paysAt\": \"start\"", Bolt);
        Create(0, "blow", "bolt");
        CreateEnemy(1.8f);
        Run(20);
        Assert.IsGreaterThan(2, _used.Count(static use => use.Ability == "bolt"));
    }

    // Without the call a decision finds it out, and with it the end of the order does, before the next decision is due.
    [TestMethod]
    [DataRow(false, 0.5f)]
    [DataRow(true, 100)]
    public void AnotherAttackOfTheGameComesAfterTheUseUnderWay(bool isSaid, float period)
    {
        Start(Jab, Jab.Replace("jab", "kick", StringComparison.Ordinal));
        EntityId user = Create(0, 0, [new Sight(15), new Brain([new AttackThreat()]) { Period = period }]);
        EntityId enemy = CreateEnemy(1.8f);
        CreateEnemy(3);
        for (int step = 0; step < 200 && _used.Count < 2; step++)
        {
            Run(0.05f);
        }
        Run(0.6f);
        Assert.HasCount(2, _used);
        Assert.IsTrue(Abilities.IsUnderWay(_world.View, user));

        _world.Attach(user, new Changes("kick", isSaid));
        Run(0.05f);
        SaveAndLoad();
        Run(3);
        Assert.AreSequenceEqual(["jab", "jab", "jab", "kick", "kick"], _used.Take(5).Select(static use => use.Ability));
        Assert.IsTrue(_used.TrueForAll(use => use.Target.Who == enemy));
        Assert.IsTrue(_ended.TrueForAll(static reason => reason == EndReason.Finished));
    }

    // Also if the content says how much a healing counts, and if somebody makes more of a threat than others.
    [TestMethod]
    [DataRow(false, 10)]
    [DataRow(true, 45)]
    public void AHealingIsAThreatOnlyToThoseWhoAreInAFightWithTheHealed(bool hasRules, double threat)
    {
        Start(Bolt);
        RuleParameters[] feels = hasRules
            ? [_reader.Read<FeelsThreat>(JsonDocument.Parse("""{ "kinds": { "ai:healing": "healed.life_share > 0 ? amount * 2 : 0" } }""").RootElement, "threat")] : [];
        EntityId peaceful = Create(0, 0, [.. MakeRules(new UseAbilities { OnlyAttackers = true }, "bolt"), .. feels]);
        EntityId hostile = Create(0, 2, [.. MakeRules(new UseAbilities(), "bolt"), .. feels]);
        CreateEnemy(3);
        EntityId drinker = CreateEnemy(9);
        if (hasRules)
        {
            _world.Attach(drinker, new ThreatBonus(ThreatSide.Made) { Add = 5 });
        }
        _world.Request(_life.SetLife, new SetLife(drinker, 20));
        Run(1);
        Drink();
        Assert.AreEqual(0, ThreatTo(peaceful));
        Assert.AreEqual(threat, ThreatTo(hostile), 1);
        Run(5);
        Assert.AreEqual(default, _brains.FindTarget(_world.View, peaceful));

        _world.Request(_life.Harm, new Harm(peaceful, 1) { Source = drinker });
        Run(0.1f);
        Drink();
        Assert.IsGreaterThan(threat - 1, ThreatTo(peaceful));

        void Drink()
        {
            _world.Request(_life.Heal, new Heal(drinker, 20) { Source = drinker });
            Run(0.1f);
        }

        double ThreatTo(EntityId observer)
        {
            Assert.IsTrue(_awareness.TryGetKnown(_world.View, observer, drinker, out KnownOther known));
            return known.Threat;
        }
    }

    [TestMethod]
    public void NobodyBeginsAnAbilityWhileTheyAreSteeredAndTheyDoOnceTheStickIsLetGo()
    {
        Start(Bolt);
        EntityId user = Create(0, "bolt");
        CreateEnemy(5);
        PlayerOrders orders = new();
        orders.Begin(_world);
        int started = 0;
        _world.Events.Listen<AbilityStarted>(_ => started++);
        OrderReply Steer(OrderPress press) => orders.Give(_orders.Steer, user, new SteerOrder(MathF.PI, 0.5f), new OrderGiving(Press: press));

        while (started == 0)
        {
            Run(0.05f);
        }
        Assert.IsNull(Steer(OrderPress.Pressed).Refusal);
        for (int step = 0; step < 40; step++)
        {
            Run(0.05f);
            Steer(OrderPress.Held);
        }
        Assert.AreEqual(1, started, "The one before the stick was taken.");
        Assert.IsEmpty(_used);

        Steer(OrderPress.LetGo);
        Run(1.5f);
        Assert.HasCount(1, _used);
    }

    [TestMethod]
    [DataRow(null, 3, "call")]
    [DataRow(8f, 3, "call")]
    [DataRow(8f, 0.1f, "bolt")]
    public void AnAbilityThatAimsAtItsUserFindsFreeGroundBesideThem(float? enemyAt, float within, string first)
    {
        Start(
            $$""" "id": "call", "targets": "point", "range": { "most": 1 }, "cooldown": { "seconds": 60 }, "ai": { "aimsAt": "self", "if": "user.life_share > 0" }, "leaves": { "create": "wolf", "until": [], "within": {{within}} } """,
            Bolt);
        EntityId user = Create(0, "call", "bolt");
        if (enemyAt is { } x)
        {
            CreateEnemy(x);
        }
        Run(8);
        Assert.AreEqual(first == "call" ? 1 : 0, _used.Count(static use => use.Ability == "call"));
        Assert.AreEqual(enemyAt is not null, _used.Exists(static use => use.Ability == "bolt"));
        if (first == "call")
        {
            Vector3 aimed = _used.Find(static use => use.Ability == "call").Target.Point!.Value.Position;
            Assert.AreEqual(0, Vector3.Distance(aimed, _world.View.GetPlace(user).Position), 0.5f);
        }
    }

    private bool IsSteering(EntityId actor)
    {
        List<EntityId> rules = [];
        _world.View.FindRules(actor, rules);
        return rules.Exists(rule => _world.View.GetParameters(rule) is Steer);
    }

    [TestMethod]
    public void ABrainDoesNotWaitForAnOwnAbilityThatSteers()
    {
        Start(
            """ "id": "charge", "targets": "enemy", "range": { "most": 9 }, "lasts": 3, "cooldown": { "seconds": 60 }, "leaves": { "attach": { "rule": "ore:steer", "direction": 0, "speed": 1 }, "to": "user", "until": "action" } """,
            """ "id": "shout", "targets": "self", "isImmediate": true, "ai": { "if": "user.life_share < 1" }, "cooldown": { "seconds": 60 }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        EntityId user = Create(0, "charge", "shout");
        CreateEnemy(8);
        Run(1.5f);
        Assert.IsTrue(IsSteering(user));
        _world.Request(_life.Harm, new Harm(user, 1));
        Run(1);
        Assert.IsTrue(IsSteering(user));
        Assert.Contains("shout", Used);
    }

    [TestMethod]
    public void AnImmediateAbilityComesInBetweenTheBlows()
    {
        Start(Blow, """ "id": "shout", "targets": "self", "isImmediate": true, "cooldown": { "seconds": 2 }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        Create(0, "blow", "shout");
        CreateEnemy(1.8f);
        Run(20);
        Assert.IsGreaterThan(3, _used.Count(static use => use.Ability == "shout"));
        Assert.IsGreaterThan(8, _used.Count(static use => use.Ability == "blow"));
        Assert.IsTrue(_ended.TrueForAll(static reason => reason == EndReason.Finished));
    }

    [TestMethod]
    public void AnImmediateAbilityComesInTheMiddleOfABlow()
    {
        Start(
            Blow.Replace("0.8", "4", StringComparison.Ordinal),
            """ "id": "shout", "targets": "self", "isImmediate": true, "ai": { "if": "user.life_share < 1" }, "cooldown": { "seconds": 60 }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        EntityId user = Create(0, "blow", "shout");
        CreateEnemy(1.8f);
        Run(2);
        _world.Request(_life.Harm, new Harm(user, 1));
        Run(1);
        Assert.AreEqual("shout", Assert.ContainsSingle(_used).Ability.ToString());

        Run(2.5f);
        Assert.AreEqual(1, _used.Count(static use => use.Ability == "blow"));
        Assert.IsTrue(_ended.TrueForAll(static reason => reason == EndReason.Finished));
    }

    // The harm and the use of the ability are told in one step, to somebody who knows the user.
    [TestMethod]
    public void AGroupHearsOfAnAbilityAndOfItsHarm()
    {
        Start(Bolt);
        _world.ThrowsOnRuleError = true;
        EntityId struck = Create(0, 0, [new Sight(15)]);
        EntityId friend = Create(-1, 0, [new Sight(15)]);
        EntityId enemy = Create(5, "bolt");
        _enemies.Add(enemy);
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5)] });
        _world.Attach(struck, new Member(group));
        _world.Attach(friend, new Member(group));
        Run(1);
        Assert.AreEqual(struck, Assert.ContainsSingle(_used).Target.Who);
        Assert.IsGreaterThan(0.4, ThreatTo(friend));

        double ThreatTo(EntityId who) => _awareness.TryGetKnown(_world.View, who, enemy, out KnownOther known) ? known.Threat : 0;
    }

    private void Join(EntityId[] members)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true });
        foreach (EntityId one in members)
        {
            _world.Attach(one, new Member(group));
        }
    }

    [TestMethod]
    public void HealerTakesWhoeverNeedsItMostAlsoWithoutAnEnemy()
    {
        Start(Heal, Bolt);
        EntityId healer = Create(0, "heal", "bolt");
        EntityId[] friends = [Create(3), Create(5)];
        Join([healer, .. friends]);
        Run(1);
        Assert.IsEmpty(_used);

        _world.Request(_life.Harm, new Harm(friends[0], 30));
        _world.Request(_life.Harm, new Harm(friends[1], 50));
        Run(0.6f);
        Assert.AreEqual(("heal", friends[1]), (_used[0].Ability, _used[0].Target.Who));
    }

    // The sign stands for a second.
    [TestMethod]
    [DataRow(true, 0f, 1, DisplayName = "of an enemy")]
    [DataRow(false, 0f, 0, DisplayName = "of a friend")]
    [DataRow(true, 1.8f, 1, DisplayName = "of an enemy, under the edge of their body")]
    [DataRow(true, 4f, 0, DisplayName = "beside them")]
    public void ASignUnderThemIsAnsweredShortlyBeforeItEnds(bool isOfEnemy, float z, int times)
    {
        Start(
            """ "id": "ward", "targets": "self", "cooldown": { "seconds": 60 }, "ai": { "if": "user.seconds_to_impact < 0.5" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """,
            """
            "id": "quake", "targets": "point", "range": { "most": 20 }, "do": [{ "delayed": { "telegraph": { "create": "mark", "seconds": 1 },
              "do": [{ "area": { "sphere": 1.5, "counts": "enemy", "do": [{ "attach": { "rule": "note" }, "to": "target" }] } }] } }]
            """);
        Create(0, "ward");
        EntityId other = isOfEnemy ? CreateEnemy(12) : Create(12);
        Run(0.5f);
        Assert.IsNull(_abilities.Use(_world, other, _abilities.Find(new("quake"))!, new(new NavigationPlace(new Vector3(0, 0, z)))));
        Run(0.4f);
        Assert.AreEqual(0, _used.Count(static use => use.Ability == "ward"));

        Run(0.8f);
        Assert.AreEqual(times, _used.Count(static use => use.Ability == "ward"));
    }

    [TestMethod]
    public void WhatIsOnIsNotTurnedOffAndBeginsOnlyWithAnEnemy()
    {
        Start(Courage);
        EntityId user = Create(0, "courage");
        Run(2);
        Assert.IsEmpty(_used);

        CreateEnemy(5);
        Run(3);
        Assert.ContainsSingle(_used);
        ChoiceAnswer answer = Assert.ContainsSingle(_brains.Explain(_world.View, user)!.Answers);
        Assert.AreEqual(AbilityReasons.NoUse, Assert.ContainsSingle(answer.Abilities).Why!.Kind);
    }

    [TestMethod]
    public void WhoeverIsInterruptedTriesAgainAtTheSameTarget()
    {
        Start(Bolt);
        EntityId user = Create(0, "bolt");
        EntityId enemy = CreateEnemy(5);
        for (int step = 0; step < 100 && !Abilities.IsUnderWay(_world.View, user); step++)
        {
            Run(0.1f);
        }
        _world.Request(_life.Harm, new Harm(user, 1) { Source = enemy });
        Run(1.2f);
        Assert.AreEqual(EndReason.Failed, _ended[0]);
        Assert.ContainsSingle(_used);
    }

    [TestMethod]
    [DataRow(6f, true)]
    [DataRow(0.3f, false)]
    public void WhoeverApproachesForAPointFollowsTheEnemyButNotEachSmallMove(float metres, bool isFollowed)
    {
        Start(Blast.Replace("\"ai\": { \"reaches\": 2 },", "", StringComparison.Ordinal));
        EntityId user = Create(-18, "blast");
        EntityId enemy = CreateEnemy(-3.2f);
        EntityId order = default;
        while (order == default)
        {
            Run(0.05f);
            order = FindOrder(user);
        }
        _world.PutBodies([new BodyPlacement(enemy, new NavigationPlace(new Vector3(-3.2f, 0, metres)))]);
        Run(0.6f);
        Assert.AreEqual(isFollowed, FindOrder(user) != order);
        Run(3);
        Assert.AreEqual(isFollowed ? metres : 0, Assert.ContainsSingle(_used).Target.Point!.Value.Position.Z, 0.01f);
    }

    [TestMethod]
    public void AnAbilityForAPointThatIsUnderWayGoesOnWhenItsTargetDies()
    {
        Start("""
            "id": "storm", "targets": ["enemy", "point"], "range": { "most": 8 }, "windUp": 1,
            "do": [{ "area": { "sphere": 2, "counts": "enemy", "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 1 }] } }] } }]
            """);
        EntityId user = Create(0, "storm");
        EntityId first = CreateEnemy(4);
        _ = CreateEnemy(-6);
        while (!Abilities.IsUnderWay(_world.View, user))
        {
            Run(0.05f);
        }
        _world.Request(_life.Kill, new Kill(first));
        Run(1.5f);
        Assert.AreEqual(4, _used[0].Target.Point?.Position.X ?? 0, 0.01f);
    }

    [TestMethod]
    public void ChoicesThatDifferInHowTheyGoForTheSameTargetAreNotTheSame()
    {
        Assert.AreNotEqual(new UseAbilities(), new UseAbilities { SameTarget = 2 });
        Assert.AreNotEqual(new UseAbilities(), new UseAbilities { OnlyFirst = true });
    }

    [TestMethod]
    public void ASummonedCreatureGuardsWhoeverSummonedItAlsoOnceTheyAreBack()
    {
        Start(""" "id": "call", "targets": "self", "leaves": { "create": "wolf", "until": [] } """);
        EntityId user = Create(0);
        Run(0.1f);
        Assert.IsNull(_abilities.Use(_world, user, _abilities.Find(new("call"))!, new(user)));
        Run(1);
        Assert.AreEqual(new Guard(user, 0.5), Assert.ContainsSingle(FindGuards()));

        _world.Request(_life.Kill, new Kill(user));
        Run(2);
        Assert.IsEmpty(FindGuards());
        _world.Request(_life.Revive, new Revive(user, 1));
        Run(2);
        Assert.AreEqual(new Guard(user, 0.5), Assert.ContainsSingle(FindGuards()));
    }

    private List<Guard> FindGuards()
    {
        List<EntityId> rules = [];
        _world.View.FindRules<Guard>(rules);
        return [.. rules.Select(rule => (Guard)_world.View.GetParameters(rule))];
    }

    private BrainWarnings _warnings = new BrainOptions { Life = null!, Awareness = null!, Orders = null!, IsHostile = null! }.Warnings;

    private void Start(params string[] abilities)
    {
        MemoryContentFiles files = new()
        {
            ["entities/all.json"] = """
                [{ "id": "stone" }, { "id": "mark", "volume": { "shape": { "kind": "sphere", "size": [3, 3, 3], "facing": 0 } } }, { "id": "wolf", "body": { "radius": 0.4, "height": 1 }, "rules": { "guards": { "rule": "ai:guard-summoner", "share": 0.5 } } }]
                """,
            ["abilities/all.json"] = $"[{string.Join(',', abilities.Select(static one => $"{{{one}}}"))}]",
        };
        foreach ((string path, string json) in _moreFiles)
        {
            files[path] = json;
        }
        GameSetup setup = new(files);
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        rules.AddProjectiles(new ProjectileOptions());
        _life = rules.AddLife(new Hundred());
        setup.AddHarmBonuses(_life);
        setup.AddLifeRegaining(_life);
        setup.Facts.AddName(new GameName("target.meters", FormulaType.Number, scope => Call("meters", MetersBetween(scope.World, scope["user"], scope["target"]))));
        _mana = rules.AddAmount("mana", new Fifty(), static who => new FullMana(who));
        rules.AddItems(new ItemOptions { LayoutOf = static (_, _) => Layout, SwitchSeconds = (_, _) => _switchSeconds });
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 4,
                BlockedSeconds = 10,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        ActorOrders orders = _orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddControl();
        rules.AddGroups(new GroupOptions());
        rules.AddFormations(new FormationOptions());
        _stances = setup.AddStances();
        setup.AddAmounts();
        setup.AddClocks();
        rules.AddRule("note", 1, new NoteRule());
        setup.AddHiding();
        rules.AddRule("spares", 1, new SparesRule());
        rules.AddRule("menace", 1, new MenaceRule(() => _awareness));
        rules.AddRule("changes", 1, new ChangesRule(() => _abilities));
        rules.AddRule("digs", 1, new DigsRule());
        setup.AddHolds(rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true }), rules.AddClaim("asleep", new ClaimOptions { HoldsTarget = true, NewOrders = NewOrdersWhileHeld.TakenForLater }));
        setup.AddLifeEffects(_life);
        _statuses = setup.AddStatuses();
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = orders,
            Entities = _entities = setup.AddEntities(),
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = (_, _) => Call("speed", 4f, share: 0.3),
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>>
            {
                ["enemy"] = (world, user, target) => Call("enemy", AreHostile(world, user, target)),
                ["friend"] = (world, user, target) => Call("friend", !AreHostile(world, user, target) && !_neutral.Contains(target)),
            },
            Amounts = new Dictionary<string, Amount> { ["mana"] = _mana },
        });
        setup.AddBelonging(_entities);
        setup.AddFindingPacks(_entities, AreHostile);
        _awareness = rules.AddAwareness(new AwarenessOptions { Life = _life, CanNotice = (world, one, other) => Call("notice", AreHostile(world, one, other) && !_breakable.Contains(other)) });
        setup.AddThreat(_awareness);
        _brains = setup.AddBrain(new BrainOptions
        {
            Life = _life,
            Awareness = _awareness,
            Orders = orders,
            IsHostile = (world, one, other) => Call("hostile", AreHostile(world, one, other) && !_breakable.Contains(other)),
            Abilities = _abilities,
            MayReplace = _mayReplace,
            MayWait = _mayWait,
            FinishesAbilities = _finishesAbilities,
            GetPriority = _getPriority,
            Warnings = _warnings,
            MakeAttack = (world, actor, target) => Abilities.MakeOrder(_abilities.Find(new(FindChange(world, actor)?.Attack ?? "jab"))!, new(target)),
        });
        _moods = setup.AddMoods(_brains, _statuses, new MoodOptions { IsOfParty = (_, who) => _party.Contains(who), IsControlled = (_, who) => _controlled.Contains(who) });
        _brains.AddChoice("by-distance", new ByDistanceChoice(_abilities));
        _brains.AddChoice("waits-for-the-pack", new WaitsForThePackChoice());
        _brains.AddChoice("drinks", new DrinksChoice(_abilities, _life));
        setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems);
        Assert.AreEqual("", string.Join('\n', problems));
        _schema = schema!;
        _reader = setup.Content.Reader;
        _names = setup.Facts;
        Open(new World(_schema, ticksPerSecond: 20, seed: 1, navigator: new DotRecastNavigator(Floor)));
    }

    private void SaveAndLoad()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        Open(World.Load(_schema, json.ToArray(), navigator: new DotRecastNavigator(Floor)));
    }

    private void Open(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.Events.Listen<AbilityEnded>(told => _ended.Add(told.Event.Reason));
        _world.Events.Listen<AbilityUsed>(told => _used.Add((told.Event.Ability.ToString(), told.Event.Target)));
    }

    private static Changes? FindChange(WorldView world, EntityId actor)
    {
        List<EntityId> rules = [];
        world.FindRules(actor, rules);
        return rules.Select(world.GetParameters).OfType<Changes>().FirstOrDefault();
    }

    private EntityId FindOrder(EntityId user)
    {
        List<EntityId> rules = [];
        _world.View.FindRules(user, rules);
        return rules.Find(rule => _world.View.GetParameters(rule) is UseAbility);
    }

    private bool AreHostile(WorldView world, EntityId one, EntityId other) => _enemies.Contains(world.GetSideOf(one)) != _enemies.Contains(world.GetSideOf(other));

    private EntityId CreateEnemy(float x, float z = 0)
    {
        EntityId enemy = Create(x, z, []);
        _enemies.Add(enemy);
        return enemy;
    }

    private EntityId Create(float x, params string[] abilities) =>
        Create(x, 0, abilities.Length == 0 ? [] : MakeRules(new UseAbilities(), abilities));

    private RuleParameters[] MakeRules(UseAbilities choice, params string[] abilities) =>
    [
        new Sight(15),
        new KnownAbilities([.. abilities.Select(name => new DefinitionReference<AbilityDefinition>(_abilities.Find(new(name))!))]),
        new Brain([choice]),
    ];

    private EntityId Create(float x, float z, RuleParameters[] rules) => _world.Create(new NewEntity
    {
        States = [_life.WithFull(), _mana.WithFull()],
        Body = new CylinderShape(0.4f, 1.8f),
        Place = new(new Vector3(x, 0, z)),
        Facing = MathF.PI / 2,
        Rules = rules,
    });

    private void Run(float seconds)
    {
        for (int step = 0; step < seconds * 20; step++)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }
}
