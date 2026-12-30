// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.Simulation.Tests.Abilities;

// Whoever steps in for somebody by abilities:guarded. The user stands at 0 and attacks the enemy along the x axis, and the guard stands beside that one.
public sealed partial class AbilityTests
{
    private const string Hit = """{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }""";

    private readonly List<Intercepted> _intercepted = [];
    private readonly List<EntityId> _hitByShots = [];

    // It is told to the guard too.
    private void NoteIntercepted(WorldEvent<Intercepted> told)
    {
        if (told.Target == told.Event.Target)
        {
            _intercepted.Add(told.Event);
        }
    }

    private EntityId StartGuarded(Guarded guarded, string ability, float enemyAt = 3, string chance = "")
    {
        Start(enemyAt, ability);
        EntityId guard = Create(enemyAt, TowardsUser, z: 1.5f);
        _world.Attach(new Attach(_enemy, chance.Length == 0 ? guarded : guarded with { Chance = Parse<Formula>(chance) }) { Source = guard });
        Run(1);
        return guard;
    }

    [TestMethod]
    [DataRow(null, 90)]
    [DataRow(DeflectsTo.Nowhere, 100)]
    [DataRow(DeflectsTo.Facing, 100, DisplayName = "Through whom they guard")]
    public void AGuardTakesAShotAndCanTurnItAway(DeflectsTo? to, double left)
    {
        EntityId guard = StartGuarded(new Guarded(2), Bow.Replace("HARM", "10", StringComparison.Ordinal), enemyAt: 8);
        if (to is { } where)
        {
            _world.PutBodies([new(guard, new NavigationPlace(new Vector3(8, 0, 1.5f))) { Facing = -TowardsUser }]);
            _world.Attach(guard, new Deflects([where]));
        }
        Assert.IsNull(Use("bow"));
        Run(10);
        Assert.AreEqual((100d, left), (EnemyLife, View.Get(guard, _life)));
        Intercepted told = Assert.ContainsSingle(_intercepted);
        Assert.AreEqual((guard, _enemy, _user, "bow"), (told.Guard, told.Target, told.Attacker, told.Ability.Value));
        Assert.AreNotEqual(default, told.Projectile);
        Assert.AreEqual(8, told.Point.X, 1);
    }

    [TestMethod]
    public void AShotThatPassesThroughTheGuardSparesWhomTheyGuard()
    {
        EntityId guard = StartGuarded(new Guarded(2), Blow);
        EntityId behind = Create(6);
        _world.Create(new NewEntity { Projectile = new Projectile(new Vector3(1, 1, 0), new Vector3(5, 0, 0), seconds: 3) { Shooter = _user, Target = _enemy, PassesThrough = 5 } });
        Run(20);
        Assert.Contains(guard, _hitByShots);
        Assert.Contains(behind, _hitByShots);
        Assert.DoesNotContain(_enemy, _hitByShots);
        Assert.ContainsSingle(_intercepted);
    }

    [TestMethod]
    public void AShotThatHasGoneThroughTheGuardSparesWhomTheyGuardAndCostsNothingMore()
    {
        EntityId guard = StartGuarded(new Guarded(2) { Costs = CostOf(20), Times = 1 }, Blow);
        _world.PutBodies([new(guard, new NavigationPlace(new Vector3(2, 0, 0))) { Facing = TowardsUser }]);
        _world.Create(new NewEntity { Projectile = new Projectile(new Vector3(1, 1, 0), new Vector3(5, 0, 0), seconds: 3) { Shooter = _user, Target = _enemy, PassesThrough = 5 } });
        Run(20);
        Assert.AreSequenceEqual([guard], _hitByShots);
        Assert.AreEqual((50d, true), (View.Get(guard, _mana), Has(_enemy, typeof(Guarded))));
    }

    [TestMethod]
    public void WhoeverWasSparedThemselvesHasTakenNoShotForAnother()
    {
        EntityId guard = StartGuarded(new Guarded(2), Blow);
        EntityId behind = Create(4.5f);
        _world.Attach(new Attach(behind, new Guarded(2)) { Source = _enemy });
        _world.Create(new NewEntity { Projectile = new Projectile(new Vector3(1, 1, 0), new Vector3(5, 0, 0), seconds: 3) { Shooter = _user, Target = _enemy, PassesThrough = 5 } });
        Run(20);
        Assert.AreSequenceEqual([guard, behind], _hitByShots);
    }

    [TestMethod]
    public void AGuardStepsInForWhoeverWearsWhatTheyGaveTheRuleTo()
    {
        EntityId guard = StartGuarded(new Guarded(2), $$""" "id": "hew", "targets": "enemy", "range": { "most": 5 }, "do": [{{Hit}}] """);
        List<EntityId> attached = [];
        View.FindRules(_enemy, attached);
        _world.End(attached.Single(rule => View.GetParameters(rule) is Guarded));
        EntityId amulet = _world.Create(new NewEntity { Item = new NewItem(_enemy, SlotSet.Of(0)) });
        _world.Land();
        _world.Attach(new Attach(amulet, new Guarded(2)) { Source = guard });
        Run(1);
        Assert.IsNull(Use("hew"));
        Run(2);
        Assert.AreEqual((100d, 90d), (EnemyLife, View.Get(guard, _life)));
    }

    [TestMethod]
    [DataRow($$"""{{Hit}}, { "attach": { "rule": "note" }, "to": "target" }""", true, 90, 100)]
    [DataRow($$"""{ "delayed": { "after": 0.5, "do": [{{Hit}}] } }""", true, 90, 100)]
    [DataRow($$"""{ "chain": { "most": 1, "within": 3, "counts": "enemy", "do": [{{Hit}}] } }""", true, 90, 100)]
    [DataRow($$"""{ "area": { "sphere": 0.8, "counts": "enemy", "do": [{{Hit}}] } }""", false, 100, 90)]
    [DataRow("""{ "attach": { "rule": "note" }, "to": "target" }""", false, 100, 100)]
    public void AGuardTakesAllOfAUseThatStrikesItsTarget(string effects, bool stepsIn, double ofGuard, double ofEnemy)
    {
        EntityId guard = StartGuarded(new Guarded(2), $$""" "id": "hew", "targets": "enemy", "range": { "most": 5 }, "do": [{{effects}}] """);
        Assert.IsNull(Use("hew"));
        Run(8);
        Assert.AreEqual((ofGuard, ofEnemy), (View.Get(guard, _life), EnemyLife));
        Assert.HasCount(stepsIn ? 1 : 0, _intercepted);
        Assert.IsFalse(stepsIn && Has(_enemy, typeof(Note)));
    }

    public static IEnumerable<(Guarded Guarded, string Guard, bool StepsIn, double Mana)> Guards =>
    [
        (new(2), "", true, 50),
        (new(0.5f), "", false, 50),
        (new(2) { Angle = 120 }, "", true, 50),
        (new(2) { Angle = 120 }, "looks away", false, 50),
        (new(2) { Marks = [Arrow] }, "", false, 50),
        (new(2) { ExceptMarks = [Arrow] }, "", true, 50),
        (new(2) { Counts = ["breakable"] }, "", false, 50),
        (new(2) { Costs = CostOf(20) }, "", true, 30),
        (new(2) { Costs = CostOf(60) }, "", false, 50),
        (new(2) { Costs = CostOf(20), Chance = Formula.FromNumber(0) }, "", false, 50),
        (new(2), "stunned", false, 50),
        (new(2), "dead", false, 50),
    ];

    [TestMethod]
    [DynamicData(nameof(Guards))]
    public void AGuardStepsInOnlyIfAllHolds(Guarded guarded, string how, bool stepsIn, double mana)
    {
        EntityId guard = StartGuarded(guarded, $$""" "id": "hew", "targets": "enemy", "range": { "most": 5 }, "do": [{{Hit}}] """);
        switch (how)
        {
            case "looks away":
                _world.PutBodies([new(guard, new NavigationPlace(new Vector3(3, 0, 1.5f))) { Facing = -TowardsUser }]);
                break;
            case "stunned":
                _world.Attach(guard, new Holds("stunned"));
                break;
            case "dead":
                _world.Request(_life.Kill, new Kill(guard));
                break;
        }
        Run(1);
        Assert.IsNull(Use("hew"));
        Run(2);
        Assert.AreEqual((stepsIn ? 100 : 90, mana), (EnemyLife, View.Get(guard, _mana)));
    }

    // The user has a power of 10, and all others have 1.
    [TestMethod]
    [DataRow("power - target.power + source.power / 10", 100)]
    [DataRow("target.power - power", 90)]
    public void TheChanceReadsAllThree(string chance, double left)
    {
        StartGuarded(new Guarded(2), $$""" "id": "hew", "targets": "enemy", "range": { "most": 5 }, "do": [{{Hit}}] """, chance: chance);
        Assert.IsNull(Use("hew"));
        Run(2);
        Assert.AreEqual(left, EnemyLife);
    }

    [TestMethod]
    public void AGuardStepsInSoManyTimesAndNobodyStepsInForThem()
    {
        EntityId guard = StartGuarded(new Guarded(2) { Times = 2 }, $$""" "id": "hew", "targets": "enemy", "range": { "most": 5 }, "do": [{{Hit}}] """);
        EntityId third = Create(3, z: 3);
        _world.Attach(new Attach(guard, new Guarded(2)) { Source = third });
        Run(1);
        for (int use = 0; use < 3; use++)
        {
            Assert.IsNull(Use("hew"));
            Run(2);
        }
        Assert.AreEqual((90d, 80d, 100d), (EnemyLife, View.Get(guard, _life), View.Get(third, _life)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "While whoever is guarded was away")]
    public void TheRulesOfAHelperEndOnceTheyAreRemoved(bool isAway)
    {
        EntityId guard = StartGuarded(new Guarded(2), Blow);
        _world.Attach(new Attach(_enemy, new SharesHarm(Formula.FromNumber(0.5f))) { Source = guard });
        _world.Request(_life.Kill, new Kill(guard));
        Run(1);
        Assert.IsTrue(Has(_enemy, typeof(Guarded)) && Has(_enemy, typeof(SharesHarm)));
        if (isAway)
        {
            _world.Leave(_enemy);
            Run(1);
        }
        _world.Remove(guard);
        Run(1);
        if (isAway)
        {
            _world.Return(_enemy);
            Run(1);
        }
        Assert.IsFalse(Has(_enemy, typeof(Guarded)) || Has(_enemy, typeof(SharesHarm)));
    }

    private void GiveStatus(string status, EntityId who, EntityId by)
    {
        _world.Attach(new Attach(who, new ActiveStatus(new DefinitionReference<StatusDefinition>(_statuses[new(status)]))) { Source = by });
        Run(1);
    }

    [TestMethod]
    public void AStatusThatAnotherHelperRenewsGoesWithThatOneAndNotWithTheOneBefore()
    {
        _moreStatuses = """{ "id": "ward", "gives": { "guard": { "rule": "abilities:guarded", "distance": 2 }, "shares": { "rule": "ore:shares-harm", "share": 0.5 } } },""";
        Start(enemyAt: 3, Blow);
        (EntityId first, EntityId second) = (Create(3, z: 1.5f), Create(3, z: -1.5f));
        GiveStatus("ward", _enemy, first);
        GiveStatus("ward", _enemy, second);
        _world.Remove(first);
        Run(1);
        Assert.AreEqual((true, true), (Has(_enemy, typeof(Guarded)), Has(_enemy, typeof(SharesHarm))));
        _world.Remove(second);
        Run(1);
        Assert.AreEqual((false, false), (Has(_enemy, typeof(Guarded)), Has(_enemy, typeof(SharesHarm))));
    }

    [TestMethod]
    public void AGuardWhoRenewsTheirStatusStepsInAsOftenAsAtFirst()
    {
        _moreStatuses = """{ "id": "ward", "gives": { "guard": { "rule": "abilities:guarded", "distance": 2, "times": 2 } } },""";
        Start(enemyAt: 3, $$""" "id": "hew", "targets": "enemy", "range": { "most": 5 }, "do": [{{Hit}}] """);
        EntityId guard = Create(3, z: 1.5f);
        GiveStatus("ward", _enemy, guard);
        for (int use = 0; use < 4; use++)
        {
            Assert.IsNull(Use("hew"));
            Run(2);
            if (use == 0)
            {
                GiveStatus("ward", _enemy, guard);
            }
        }
        Assert.AreEqual((90d, 70d), (EnemyLife, View.Get(guard, _life)));
    }

    [TestMethod]
    [DataRow("\"distance\": 0", "'distance' is above 0")]
    [DataRow("\"distance\": 2, \"times\": 0", "'times' is 1 or more")]
    [DataRow("\"distance\": 2, \"angle\": 400", "'angle' is above 0")]
    [DataRow("\"distance\": 2, \"counts\": \"friend\"", "There is no kind of target 'friend'")]
    [DataRow("\"distance\": 2, \"costs\": { \"rage\": 5 }", "no amount 'rage'")]
    [DataRow("\"distance\": 2, \"chance\": \"user.power\"", "'chance' reads the 'user'")]
    [DataRow("\"distance\": 2, \"marks\": [\"beam\"]", "No ability has the mark 'beam'")]
    public void AFaultInTheRuleOfAGuardIsFoundAtLoad(string members, string message)
    {
        _moreEntities = $$"""{ "id": "ward", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "guard": { "rule": "abilities:guarded", {{members}} } } },""";
        Assert.Contains(message, Assert.ContainsSingle(Build(Bow.Replace("HARM", "10", StringComparison.Ordinal))).Message);
    }
}
