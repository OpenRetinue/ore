// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private EntityId GivePotion(int uses, string sip = Sip)
    {
        _moreEntities = $$"""{ "id": "potion", "isItem": true, "use": { "ability": "sip", "uses": {{uses}} } }, """;
        Start(enemyAt: 2, Blow, sip);
        EntityId potion = _world.Create(_entities.Make(new DefinitionId("potion")) with { Item = new NewItem(_user) });
        _world.ChangeAmount(new(_user, _mana, -50));
        Run(1);
        return potion;
    }

    // At step 12 a blow is in its wind-up, and at 14 in its recovery.
    [TestMethod]
    [DataRow("blow", 12)]
    [DataRow("blow", 14)]
    [DataRow("walk", 12)]
    public void AnImmediateUseInterruptsNothing(string what, int at)
    {
        List<string> without = Trace(sips: false);
        List<string> with = Trace(sips: true);
        Assert.AreEqual(1, with.RemoveAll(static told => told.EndsWith("used sip", StringComparison.Ordinal)));
        Assert.AreSequenceEqual(without, with);

        List<string> Trace(bool sips)
        {
            EntityId potion = GivePotion(uses: 2);
            _told.Clear();
            List<string> trace = [];
            if (what == "walk")
            {
                Walk();
            }
            else
            {
                Assert.IsNull(Use("blow"));
            }
            for (int step = 0; step < 40; step++)
            {
                if (sips && step == at)
                {
                    Assert.IsNull(_abilities.UseItem(_world, _user, potion, new(_user)));
                }
                Run(1);
                Assert.AreEqual(sips && step >= at ? 20 : 0, Mana);
                trace.AddRange(_told.Select(told => $"{step} {told}"));
                trace.Add($"{step} at {View.GetPlace(_user).Position}");
                _told.Clear();
            }
            Assert.IsTrue(View.Exists(potion));
            Assert.AreEqual(sips ? 1 : 2, View.GetLeft(potion));
            return trace;
        }
    }

    [TestMethod]
    public void OfTwoImmediateUsesInAStepTheSecondFindsWhatTheFirstHasLeft()
    {
        EntityId potion = GivePotion(uses: 1);
        _told.Clear();
        Assert.IsNull(_abilities.UseItem(_world, _user, potion, new(_user)));
        Assert.IsNull(_abilities.UseItem(_world, _user, potion, new(_user)));
        Run(2);
        Assert.AreEqual(20, Mana);
        Assert.IsFalse(View.Exists(potion));
        AssertTold("used sip");
    }

    [TestMethod]
    [DataRow(true, "abilities:wrong_target", DisplayName = "Not for them, and the item is not theirs")]
    [DataRow(false, "ore:nothing-missing", DisplayName = "Full, and too far away")]
    public void OfTwoReasonsAgainstAnItemTheButtonAndTheOrderNameTheSame(bool isOfAnother, string reason)
    {
        EntityId potion = GivePotion(uses: 2, isOfAnother ? Sip : """
            "id": "sip", "targets": "enemy", "range": { "most": 0.5 }, "isImmediate": true, "do": [{ "gives": { "mana": 20 }, "to": "target" }]
            """);
        if (isOfAnother)
        {
            potion = _world.Create(_entities.Make(new DefinitionId("potion")) with { Item = new NewItem(_enemy) });
            Run(1);
        }
        AbilityTarget target = new(_enemy);

        Assert.AreEqual(reason, _abilities.CheckItem(View, _user, potion, target)?.Kind.Value);
        Assert.IsFalse(_world.TryAttach(new Attach(_user, Simulation.Abilities.Abilities.MakeOrder(Find("sip"), target, item: potion)), out _, out Refusal? refusal));
        Assert.AreEqual(reason, refusal?.Kind.Value);
    }

    [TestMethod]
    public void AnImmediateUseNeedsAUserWhoCanActAndATargetInReach()
    {
        EntityId potion = GivePotion(uses: 2);
        _told.Clear();
        // The hold has not landed yet at the call.
        _world.Attach(_user, new Holds("stunned"));
        Assert.IsNull(_abilities.UseItem(_world, _user, potion, new(_user)));
        Run(1);
        AssertTold($"refused sip: {AbilityReasons.CannotAct}");
        Assert.AreEqual(AbilityReasons.CannotAct, _abilities.CheckItem(View, _user, potion, new(_user))!.Kind);
        Assert.AreEqual(0, Mana);

        Start(enemyAt: 9, Blow, Sip, """ "id": "poke", "targets": "enemy", "range": { "most": 5 }, "isImmediate": true, "do": [{ "attach": { "rule": "note" }, "to": "target" }] """);
        Assert.AreEqual(AbilityReasons.TooFar, Use("poke")!.Kind);
        Assert.IsNull(_abilities.Use(_world, _enemy, Find("sip"), new(_enemy)));
        _world.Attach(_enemy, new Hidden { Targetable = false });
        Assert.AreEqual(Refusal.NotTargetable.Kind, Use("poke")!.Kind);
    }

    [TestMethod]
    [DataRow("stunned")]
    [DataRow("asleep")]
    public void WhoeverIsHeldCanUseWhatIsUsableWhileHeld(string condition)
    {
        Assert.AreEqual(HoldWith(sips: false), HoldWith(sips: true));

        int HoldWith(bool sips)
        {
            EntityId potion = GivePotion(uses: 1, Sip + """, "usableWhileHeld": true """);
            EntityId hold = _world.Attach(_user, new Hold { Condition = condition, Seconds = 1 });
            Run(3);
            if (sips)
            {
                Assert.IsNull(Check("sip", new(_user)));
                Assert.IsNull(_abilities.CheckItem(View, _user, potion, new(_user)));
                Assert.IsNull(_abilities.UseItem(_world, _user, potion, new(_user)));
            }
            Run(1);
            Assert.AreEqual(sips ? 20 : 0, Mana);
            int steps = 0;
            for (; View.Exists(hold); steps++)
            {
                Run(1);
            }
            Assert.IsGreaterThan(0, steps);
            return steps;
        }
    }

    [TestMethod]
    public void WhatIsUsableWhileHeldIsStillRefusedToTheDownAndByWhatStopsIt()
    {
        EntityId potion = GivePotion(uses: 1, Sip + """, "usableWhileHeld": true, "stoppedBy": "asleep" """);
        EntityId hold = _world.Attach(_user, new Hold { Condition = "asleep", Seconds = 9 });
        Run(1);
        Refusal why = _abilities.CheckItem(View, _user, potion, new(_user))!;
        Assert.AreEqual((AbilityReasons.CannotAct, "asleep"), (why.Kind, why.Condition!.Name));

        _world.End(hold);
        _world.Request(_life.Harm, new Harm(_user, 100));
        Run(1);
        Assert.AreEqual(AbilityReasons.CannotAct, _abilities.CheckItem(View, _user, potion, new(_user))!.Kind);
    }

    [TestMethod]
    public void AnImmediateToggleTurnsOffAgain()
    {
        Start(enemyAt: 2, """ "id": "courage", "targets": "self", "isImmediate": true, "leaves": { "attach": { "rule": "note" }, "to": "user", "isToggle": true } """);
        foreach (bool isOn in (ReadOnlySpan<bool>)[true, false])
        {
            Assert.IsNull(_abilities.Use(_world, _user, Find("courage"), new(_user)));
            Run(2);
            Assert.AreEqual(isOn, Has(_user, typeof(Note)));
        }
    }
}
