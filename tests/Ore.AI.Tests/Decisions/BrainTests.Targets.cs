// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.AI.Targets;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.AI.Tests.Decisions;

public sealed partial class BrainTests
{
    [TestMethod]
    public void ThePreferredEnemyIsAttackedAndAnotherOnlyIfTheyAreBetterByMoreThanTheMargin()
    {
        // The scores are below 0, and equal at first, so that the nearer one goes first.
        EntityId actor = CreateAt(0, 0, new Sight(30), ReadBrain("""{ "choice": "ai:attack-threat", "prefers": { "weak": "-target.life_share" } }"""));
        EntityId near = CreateEnemy(0, 4);
        EntityId far = CreateEnemy(6, 0);
        Run(1, actor);
        AssertOrders("Fight 1");
        _world.Request(_life.Harm, new Harm(far, 8));
        Run(1, actor);
        AssertOrders();
        _world.Request(_life.Harm, new Harm(far, 8));
        Run(1, actor);
        AssertOrders("Fight 2");
        _world.Remove(far);
        Run(1, actor);
        Assert.AreEqual("Fight 1", _orders[^1]);
        _world.Remove(near);
        Run(1, actor);
        Assert.AreEqual("none", _orders[^1]);
    }

    [TestMethod]
    public void AnActorTurnsToAnEnemyWithRoomForAnotherAttackerAndStaysThere()
    {
        _attackLimit = 1;
        EntityId near = CreateEnemy(0, 4);
        _ = CreateEnemy(6, 0);
        EntityId other = CreateAt(0, 2);
        EntityId order = _world.Attach(other, new Fight(near));
        Run(1, other);
        AssertOrders("Fight 0");
        EntityId actor = CreateAt(0, 0, new Sight(30), ReadBrain("""{ "choice": "ai:attack-threat", "prefers": { "room": "attack_room >= 1 ? 1 : 0" } }"""));
        Run(2, actor);
        AssertOrders("none", "Fight 1");
        _world.End(order);
        Run(2, actor);
        AssertOrders();
    }

    [TestMethod]
    public void OfAPackThatComesFromAfarOnlyAsManyAsMayAttackGoToTheSameEnemy()
    {
        _attackLimit = 4;
        EntityId[] enemies = [CreateEnemy(-1, 9), CreateEnemy(1, 9.5f)];
        ReadOnlySpan<int> places = [0, 1, 2, 3, 4, 5, 6, 7];
        foreach (int place in places)
        {
            CreateAt((place % 4) - 1.5f, -8 - (place / 4), new Sight(30), ReadBrain("""{ "choice": "ai:attack-threat", "prefers": { "room": "attack_room >= 1 ? 1 : 0" } }"""));
        }
        Run(1.5f, enemies[0]);

        List<EntityId> coming = [];
        _world.View.FindNear(new(0, 0, -5), 6, coming);
        int[] counts = [.. enemies.Select(enemy => coming.Count(who => ActorOrders.TryGetApproach(_world.View, who, out CurrentApproach approach) && approach.Wanted.Target == enemy))];
        Assert.AreSequenceEqual([4, 4], counts, string.Join(' ', counts));
    }

    [TestMethod]
    public void WithInSightNobodyWhoIsOnlyRememberedIsANewTargetAndAnOrderGoesOn()
    {
        _standsStill = true;
        EntityId actor = CreateAt(0, 0, new Sight(30), ReadBrain("""{ "choice": "ai:attack-threat", "only": "in_sight" }"""));
        EntityId enemy = CreateEnemy(0, 5);
        Run(1, actor);
        AssertOrders("Fight 1");
        _wall.Z = 2.5f;
        Run(2, actor);
        AssertOrders();
        List<EntityId> line = [];
        _world.View.FindStack(actor, Line, line);
        _world.End(line[0]);
        _world.Request(_life.Harm, new Harm(actor, 1) { Source = enemy });
        Run(2, actor);
        AssertOrders("none");
        _wall.Z = null;
        Run(1, actor);
        AssertOrders("Fight 1");
    }

    [TestMethod]
    public void WhoeverIsTheGreatestThreatToTheLeaderCanBePreferredAlsoWhileTheLeaderDoesNothing()
    {
        EntityId leader = CreateAt(0, 0, new Sight(30));
        EntityId companion = CreateAt(0, 1, new Sight(30), new Guard(leader), ReadBrain("""
            { "choice": "ai:attack-threat", "only": "threat_to_leader > 0", "prefers": { "leader": "threat_to_leader" } }
            """));
        EntityId weak = CreateEnemy(0, 5);
        EntityId strong = CreateEnemy(5, 0);
        EntityId own = CreateEnemy(-5, 0);
        _world.Request(_life.Harm, new Harm(companion, 30) { Source = own });
        Run(1, companion);
        AssertOrders();
        _world.Request(_life.Harm, new Harm(leader, 5) { Source = weak });
        _world.Request(_life.Harm, new Harm(leader, 10) { Source = strong });
        Run(1, companion);
        AssertOrders("Fight 3");
    }

    [TestMethod]
    public void AnAttackThatIsForTheFirstEnemyOnlyIsNotTriedAgainstTheNext()
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), ReadBrain("""{ "choice": "ai:attack-threat", "onlyFirst": true }"""));
        EntityId near = CreateEnemy(0, 4);
        CreateEnemy(6, 0);
        _unreachable.Add(near);
        Run(1, actor);
        AssertOrders();
        Assert.AreEqual("they cannot attack the first enemy from here, and no other counts", Assert.ContainsSingle(_brains.Explain(_world.View, actor)!.Answers).Why);

        _unreachable.Clear();
        Run(1, actor);
        AssertOrders("Fight 1");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnOrderUnderWayDoesNotHoldTheFirstPlaceAgainstAMuchGreaterThreat(bool onlyFirst)
    {
        _standsStill = true;
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat { OnlyFirst = onlyFirst }]));
        EntityId near = CreateEnemy(0, 4);
        EntityId strong = CreateEnemy(6, 0);
        _world.Request(_life.Harm, new Harm(actor, 2) { Source = near });
        Run(1, actor);
        AssertOrders("Fight 1");
        _world.Request(_life.Harm, new Harm(actor, 20) { Source = strong });
        Run(1, actor);
        AssertOrders("Fight 2");
    }

    [TestMethod]
    public void AForcedTargetWhomOnlyTheLeaderKnowsIsTheFirst()
    {
        _standsStill = true;
        EntityId leader = CreateAt(0, 0);
        EntityId actor = CreateAt(0, 1, new Sight(30), new Guard(leader), new Brain([new AttackThreat { OnlyFirst = true }]));
        CreateEnemy(4, 0);
        EntityId hidden = CreateEnemy(0, 6);
        _wall.Z = 3;
        Run(1, actor);
        AssertOrders("Fight 2");
        _world.Attach(leader, new Fight(hidden));
        Force(actor, hidden);
        Run(1, actor);
        AssertOrders("Fight 3");
    }

    [TestMethod]
    public void TheReportSaysWhatEachConsiderationGaveAndWhatIsInfiniteCountsAsNothing()
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), ReadBrain("""
            { "choice": "ai:attack-threat", "within": 8, "only": "distance > 1",
              "prefers": { "threat": "threat_share", "near": "nearness", "since": "seconds_since_threat > 100 ? seconds_since_threat : 0" } }
            """));
        EntityId weak = CreateEnemy(0, 4);
        EntityId strong = CreateEnemy(6, 0);
        EntityId harmless = CreateEnemy(0, -2);
        EntityId beside = CreateEnemy(-0.9f, 0);
        // So that nobody moves.
        _unreachable.UnionWith([weak, strong, harmless, beside]);
        Run(1, actor);
        _world.Request(_life.Harm, new Harm(actor, 10) { Source = weak });
        _world.Request(_life.Harm, new Harm(actor, 20) { Source = strong });
        _world.Attach(actor, new TargetBonus(0.5));
        _world.Step();

        IReadOnlyList<EnemyAnswer> answers = Assert.ContainsSingle(_brains.Explain(_world.View, actor)!.Answers).Enemies;
        Assert.AreSequenceEqual(
            [$"{harmless} threat 0 near 0.75 since 0 ai:target-bonus 0.5", $"{weak} threat 0.5 near 0.5 since 0 ai:target-bonus 0.5", $"{strong} threat 1 near 0.25 since 0 ai:target-bonus 0.5"],
            answers.Where(static answer => !answer.IsLeftOut)
                .Select(static answer => FormattableString.Invariant($"{answer.Who} {string.Join(' ', answer.Parts.Select(static part => FormattableString.Invariant($"{part.Name} {part.Score:0.##}")))}")));
        Assert.AreEqual(beside, Assert.ContainsSingle(static answer => answer.IsLeftOut, answers).Who);
    }

    [TestMethod]
    [DataRow(30f, DisplayName = "in sight")]
    [DataRow(1f, DisplayName = "beyond the range of sight")]
    [DataRow(null, DisplayName = "without sight, by what a friend tells")]
    public void WhileNobodyIsAThreatTheTargetChangesOnlyForSomebodyClearlyNearer(float? range)
    {
        Member member = new(CreateGroup(new SharedAwareness(0.5)));
        Brain brain = new([new AttackThreat()]);
        EntityId actor = range is { } meters ? CreateAt(0, 0, brain, member, new Sight(meters)) : CreateAt(0, 0, brain, member);
        CreateAt(0, -1, new Sight(30), member);
        List<EntityId> enemies = [];
        Meet(0, 20);
        AssertOrders("Fight 2");
        Meet(19, 0);
        AssertOrders();
        Meet(-12, 0);
        AssertOrders("Fight 4");

        void Meet(float x, float z)
        {
            enemies.Add(CreateEnemy(x, z));
            // So that nobody moves.
            _standsStill = true;
            foreach (EntityId enemy in enemies)
            {
                _world.Request(_life.Harm, new Harm(actor, 1) { Source = enemy });
                _world.Attach(actor, new ThreatChange(enemy));
            }
            Run(1, actor);
        }
    }

    [TestMethod]
    public void WhoeverIsNoThreatAnyMoreIsLeftBeforeTheNextLook()
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat()]) { Period = 30 });
        EntityId one = CreateEnemy(0, 4);
        EntityId two = CreateEnemy(4, 0);
        _world.Request(_life.Harm, new Harm(actor, 40) { Source = one });
        _world.Request(_life.Harm, new Harm(actor, 20) { Source = two });
        Run(1, actor);
        Assert.AreEqual("Fight 1", _orders[^1]);
        _world.Attach(actor, new ThreatChange(one));
        Run(1, actor);
        Assert.AreEqual("Fight 2", _orders[^1]);
    }

    private sealed record ThreatChange(EntityId Other) : RuleParameters
    {
        public double Factor { get; init; }

        public double Added { get; init; }
    }

    private sealed class ThreatChangeRule(Awareness awareness) : Rule<ThreatChange>, IReactTo<Attached>
    {
        private readonly Awareness _awareness = awareness;

        public void React(RuleContext rule, in Attached happened) => _awareness.ChangeThreat(rule, rule.Owner, Parameters(rule).Other, Parameters(rule).Factor, Parameters(rule).Added);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AKeptTargetIsLeftForNoThreatButForAForcedTargetAndWhenItDies(bool keeps)
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat { KeepsTarget = keeps }]));
        EntityId near = CreateEnemy(0, 3);
        EntityId strong = CreateEnemy(6, 0);
        Run(1, actor);
        AssertOrders("Fight 1");
        _world.Request(_life.Harm, new Harm(actor, 20) { Source = strong });
        Run(0.6f, actor);
        AssertOrders(keeps ? [] : ["Fight 2"]);
        if (!keeps)
        {
            return;
        }
        Force(actor, strong);
        Run(0.6f, actor);
        AssertOrders("Fight 2");
        _world.Request(_life.Kill, new Kill(strong));
        Run(0.6f, actor);
        Assert.AreEqual("Fight 1", _orders[^1]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARememberedTargetIsFoughtOnOutOfSightUntilItDies(bool remembers)
    {
        EntityId actor = CreateAt(0, 0, new Sight(8), new Brain([new AttackThreat { RemembersTarget = remembers }]));
        EntityId enemy = CreateEnemy(0, 5);
        Run(1, actor);
        AssertOrders("Fight 1");
        _world.PutBodies([new(enemy, At(18, -18))]);
        Run(4, actor);
        AssertOrders(remembers ? [] : ["none"]);
        _world.Request(_life.Kill, new Kill(enemy));
        Run(0.2f, actor);
        AssertOrders(remembers ? ["none"] : []);
    }

    [TestMethod]
    public void ARememberedTargetThatIsTooFarAwayNoLongerCounts()
    {
        _standsStill = true;
        EntityId actor = CreateAt(0, 0, new Sight(8), new Brain([new AttackThreat { RemembersTarget = true, KeepsTarget = true, Within = 10 }]));
        EntityId enemy = CreateEnemy(0, 5);
        Run(1, actor);
        AssertOrders("Fight 1");
        _world.PutBodies([new(enemy, At(18, -18))]);
        Run(4, actor);
        _ = CreateEnemy(0, 5);
        Run(1, actor);
        AssertOrders("Fight 2");
    }
}
