// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.AI.Targets;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.AI.Tests.Decisions;

public sealed partial class AbilityChoiceTests
{
    // The second is farther away, so only a forced target turns the user to them.
    [TestMethod]
    [DataRow("during the ability", "1 2 2")]
    [DataRow("in the cooldown", "1 2 2")]
    [DataRow("somebody whom it does not fit", "1 1 1")]
    public void AForcedTargetTurnsAnAbilityThatRepeatsBeforeItIsReadyAgain(string what, string struck)
    {
        Start("""
            "id": "slam", "repeats": true, "cooldown": { "seconds": 1.5 }, "targets": "enemy", "range": { "most": 8 }, "windUp": 1, "recovery": 0.5, "ai": { "if": "target.life_share > 0.5" }, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }]
            """);
        EntityId user = Create(0, 0, MakeRules(new UseAbilities { Within = 14 }, "slam"));
        EntityId first = CreateEnemy(3);
        EntityId second = CreateEnemy(-6);
        if (what == "somebody whom it does not fit")
        {
            _world.Request(_life.Harm, new Harm(second, 60));
        }
        while (what == "in the cooldown" ? _used.Count == 0 || Abilities.IsUnderWay(_world.View, user) : !Abilities.IsUnderWay(_world.View, user))
        {
            Run(0.05f);
        }
        Force(user, second);
        List<int> targets = [1];
        long end = _world.Tick + (20 * _world.TicksPerSecond);
        while (_used.Count < 3 && _world.Tick < end)
        {
            Run(0.05f);
            int now = _brains.FindTarget(_world.View, user) == second ? 2 : 1;
            if (targets[^1] != now)
            {
                targets.Add(now);
            }
        }

        Assert.AreEqual(struck, string.Join(' ', _used.Select(use => use.Target.Who == first ? 1 : 2)));
        // They turn once and not to and fro.
        Assert.AreEqual(struck == "1 1 1" ? "1" : "1 2", string.Join(' ', targets));
    }

    // The jab reaches only the other enemy, and the bolt whoever is within 8 m. What it lacks for the moment is no reason to turn from the forced one.
    [TestMethod]
    [DataRow("\"cooldown\": { \"seconds\": 60 }", 6, false, false)]
    [DataRow("\"costs\": { \"mana\": 40 }", 6, false, false)]
    [DataRow("\"cooldown\": { \"seconds\": 60 }", 12, false, true)]
    [DataRow("\"cooldown\": { \"seconds\": 60 }", 12, true, true)]
    public void WhoeverCanUseNothingOnTheForcedTargetTurnsToOthers(string bolt, float forcedAt, bool isAtBeat, bool turns)
    {
        Start(Jab, $$"""
            "id": "bolt", "targets": "enemy", "range": { "most": 8 }, {{bolt}}, "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 1 }] } }]
            """);
        EntityId user = Create(0, 0, MakeRules(new UseAbilities { InPlace = true, Every = isAtBeat ? 0.5f : null }, "jab", "bolt"));
        EntityId other = CreateEnemy(1.5f);
        EntityId forced = CreateEnemy(-forcedAt);
        Force(user, forced);
        Run(5);

        Assert.IsNotEmpty(_used);
        Assert.IsTrue(_used.TrueForAll(use => use.Target.Who == (turns ? other : forced)));
    }

    [TestMethod]
    public void AnAbilityOfAnotherSetThatCoolsDownKeepsThemAtTheForcedTargetToo()
    {
        Start(Jab, """
            "id": "bolt", "targets": "enemy", "range": { "most": 8 }, "cooldown": { "seconds": 60 }, "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 1 }] } }]
            """);
        EntityId ranger = CreateRanger(new UseAbilities { InPlace = true, OtherSets = new() }, "jab", "bolt");
        Force(ranger, CreateEnemy(-6));
        Run(3);
        _world.ChooseSet(new ChooseSet(ranger, 0));
        CreateEnemy(1.5f);
        Run(5);

        Assert.AreEqual(0, _world.View.GetChosenSet(ranger));
        Assert.AreEqual("bolt", string.Join(' ', _used.Select(static use => use.Ability)));
    }

    // They decide by no period within the test, and the enemy is still on the way.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoeverCountsEnemiesFromTheirOrderDecidesOnceOneTurnsToThem(bool isLoaded)
    {
        Start(Jab);
        EntityId user = Create(0, 0, [new Sight(15), new KnownAbilities([new(_abilities.Find(new("jab"))!)]),
            new Brain([new UseAbilities { OnlyAttackers = true, AttackersFrom = AttackMoment.Order, Within = 12 }]) { Period = 1000 }]);
        EntityId enemy = CreateEnemy(10);
        Run(1);
        Assert.AreEqual(default, FindOrder(user));
        if (isLoaded)
        {
            SaveAndLoad();
        }
        foreach (RuleParameters rule in MakeRules(new UseAbilities(), "jab"))
        {
            _world.Attach(enemy, rule);
        }
        Run(1);

        Assert.AreNotEqual(default, FindOrder(user));
    }

    [TestMethod]
    [DataRow("breaks off", "2 2")]
    [DataRow("finishes first", "1 2")]
    [DataRow("orders do not end it", "1 2")]
    [DataRow("out of reach", "1 1")]
    public void AForcedTargetBreaksOffAnAbilityOnlyIfTheyThenGoForThem(string what, string targets)
    {
        Start($$"""
            "id": "slam", "targets": "enemy", "range": { "most": 8 }, "windUp": 2, "recovery": 1, "moveEnds": {{(what == "orders do not end it" ? "false" : "true")}}, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }]
            """);
        EntityId user = Create(0, 0, MakeRules(new UseAbilities { Within = 8 }, "slam"));
        EntityId first = CreateEnemy(3);
        EntityId second = CreateEnemy(what == "out of reach" ? -12 : -6);
        while (!Abilities.IsUnderWay(_world.View, user))
        {
            Run(0.05f);
        }
        Run(0.5f);
        Force(user, second, interrupts: what != "finishes first");
        Run(7);
        Assert.AreEqual(targets, string.Join(' ', _used.Take(2).Select(use => use.Target.Who == first ? 1 : 2)));
    }

    private EntityId Force(EntityId user, EntityId target, bool interrupts = false) => _world.Attach(new Attach(user, new ForcedTarget { InterruptsAbility = interrupts }) { Source = target });
}
