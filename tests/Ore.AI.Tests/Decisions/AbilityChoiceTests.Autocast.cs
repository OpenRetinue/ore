// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Decisions;

/// <content>Abilities that a player has switched on, between the orders of the player.</content>
public sealed partial class AbilityChoiceTests
{
    private const string Mend = """
        "id": "mend", "targets": "self", "windUp": 0.6, "recovery": 0.2, "cooldown": { "seconds": 2 }, "ai": { "autocast": true, "if": "user.life_share > 0" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }]
        """;

    private const string Guard = """
        "id": "guard", "targets": "self", "isImmediate": true, "cooldown": { "seconds": 5 }, "ai": { "autocast": true, "if": "user.life_share > 0" }, "do": [{ "attach": { "rule": "note" }, "to": "user" }]
        """;

    private static readonly string Hack = Jab.Replace("\"id\": \"jab\",", "\"id\": \"jab\", \"takesPlace\": true,", StringComparison.Ordinal);

    private static readonly UseAbilities ByThemselves = new()
    {
        Autocast = AutocastDefault.Off,
        BetweenOrders = new() { Attack = AttackGap.Recovery },
        InPlace = true,
        OnlyAttackers = true,
    };

    [TestMethod]
    [DataRow(0.4f)]
    [DataRow(0f)]
    public void WhatIsSwitchedOnComesBetweenTwoBlowsWhichThenGoOn(float recovery)
    {
        Start(Hack.Replace("\"recovery\": 0.4", FormattableString.Invariant($"\"recovery\": {recovery}"), StringComparison.Ordinal), Mend);
        (EntityId hero, EntityId enemy) = BeginAttack("jab", "mend");
        Run(3);
        Assert.DoesNotContain("mend", Used, "Nobody has switched it on.");

        Switch(hero, "mend", isOn: true);
        bool hasUsed = false;
        for (int step = 0; step < 120; step++)
        {
            Run(0.05f);
            hasUsed |= IsUsing(hero, "mend");
            Assert.AreNotEqual(0, _world.View.GetClaims(enemy, _orders.Attackers).Length, "They keep their turn.");
        }
        Assert.IsTrue(hasUsed);
        int first = Used.IndexOf("mend");
        Assert.AreEqual("jab", Used[first + 1]);
        Assert.IsGreaterThan(first + 1, Used.LastIndexOf("mend"));
        Assert.IsTrue(_ended.TrueForAll(static reason => reason == EndReason.Finished), "Nothing is broken off.");
    }

    [TestMethod]
    [DataRow(6, true)]
    [DataRow(10, false)]
    public void WhatEndsABlowComesBetweenAtOnceAndSendsNobodyOff(float otherAt, bool isInReach)
    {
        Start(Hack + """, "endedBy": ["spell"]""", Bolt.Replace("\"most\": 8", "\"least\": 3, \"most\": 8", StringComparison.Ordinal) + """, "marks": ["spell"], "ai": { "autocast": true }""");
        EntityId hero = Create(0, 0, MakeRules(ByThemselves with { OnlyAttackers = false }, "jab", "bolt"));
        EntityId enemy = CreateEnemy(1.4f);
        CreateEnemy(0, otherAt);
        Run(0.05f);
        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new("jab"))!, new(enemy)));
        RunUntilUsing(hero, "jab");
        Switch(hero, "bolt", isOn: true);
        Run(2.5f);

        Assert.AreEqual(isInReach, Used.Contains("bolt"));
        Assert.AreEqual(isInReach, _ended.Contains(EndReason.Cancelled), "It cuts the recovery short.");
        Assert.AreEqual("jab", Used[^1]);
        Assert.AreEqual(0, _world.View.GetPlace(hero).Position.Z, 0.5f);
    }

    [TestMethod]
    [DataRow("attack")]
    [DataRow("walk")]
    [DataRow("stop")]
    public void AnOrderDuringWhatCameBetweenEndsItAndTheOrderBelow(string what)
    {
        Start(Hack, Mend);
        (EntityId hero, EntityId enemy) = BeginAttack("jab", "mend");
        EntityId other = CreateEnemy(0, 1.4f);
        Switch(hero, "mend", isOn: true);
        RunUntilUsing(hero, "mend");
        _used.Clear();
        Refusal? refusal = null;
        switch (what)
        {
            case "attack":
                refusal = _abilities.Use(_world, hero, _abilities.Find(new("jab"))!, new(other));
                break;
            case "walk":
                _world.Attach(hero, new MoveTo(new Walk(new NavigationPlace(new Vector3(-6, 0, 0)), 4)));
                break;
            default:
                using (PlayerOrders player = new())
                {
                    player.Begin(_world);
                    refusal = player.Give(_orders.Stop, hero, new StopOrder()).Refusal;
                }
                break;
        }
        Assert.IsNull(refusal);
        Run(0.5f);
        Assert.DoesNotContain("mend", Used);
        Assert.IsTrue(_used.TrueForAll(use => use.Target.Who == other));
        Assert.AreEqual(0, _world.View.GetClaims(enemy, _orders.Attackers).Length);
    }

    [TestMethod]
    public void TheOrderBelowGoesAfterWhoeverLeftTheReachMeanwhile()
    {
        Start(Hack, Mend);
        (EntityId hero, EntityId enemy) = BeginAttack("jab", "mend");
        Switch(hero, "mend", isOn: true);
        RunUntilUsing(hero, "mend");
        _world.Attach(hero, new Hold { Condition = "stunned", Seconds = 1 });
        _world.Attach(enemy, new MoveTo(new Walk(new NavigationPlace(new Vector3(5, 0, 0)), 5)));
        Run(0.9f);
        _used.Clear();
        Run(3);
        Assert.Contains("jab", Used);
        Assert.IsGreaterThan(3, _world.View.GetPlace(hero).Position.X);
    }

    [TestMethod]
    public void AnotherOrderInFrontOfWhatCameBetweenEndsTheTurn()
    {
        Start(Hack, Mend);
        (EntityId hero, EntityId enemy) = BeginAttack("jab", "mend");
        Switch(hero, "mend", isOn: true);
        RunUntilUsing(hero, "mend");
        _world.Attach(new Attach(hero, new MoveTo(new Walk(new NavigationPlace(new Vector3(-6, 0, 0)), 4))) { Placing = Placing.InFront });
        Run(1);
        Assert.IsTrue(_world.View.TryGetWalk(hero, out _));
        Assert.AreEqual(0, _world.View.GetClaims(enemy, _orders.Attackers).Length);
    }

    [TestMethod]
    public void AnotherOrderPutInFrontDuringAStunEndsTheTurnOnceItIsOver()
    {
        Start(Hack, Mend.Replace("0.6", "3", StringComparison.Ordinal));
        (EntityId hero, EntityId enemy) = BeginAttack("jab", "mend");
        RunUntilUsing(hero, "jab");
        _world.Attach(hero, new Hold { Condition = "asleep", Seconds = 0.5f });
        Run(0.1f);
        _world.Attach(new Attach(hero, new UseAbility(_abilities.ReferenceOf(_abilities.Find(new("mend"))!), new(hero)) { IsOnce = true }) { Placing = Placing.InFront });
        Run(1);
        Assert.IsTrue(IsUsing(hero, "mend"));
        Assert.AreEqual(0, _world.View.GetClaims(enemy, _orders.Attackers).Length);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AClickInTheRecoveryWaitsForItsEndWhetherSomethingIsOnOrNot(bool isOn)
    {
        Start(Hack.Replace("\"recovery\": 0.4", "\"recovery\": 1", StringComparison.Ordinal), Mend);
        (EntityId hero, _) = BeginAttack("jab", "mend");
        EntityId other = CreateEnemy(0, 8);
        if (isOn)
        {
            Switch(hero, "mend", isOn: true);
        }
        for (int step = 0; step < 100 && _used.Count == 0; step++)
        {
            Run(0.05f);
        }
        Run(0.1f);
        Vector3 before = _world.View.GetPlace(hero).Position;
        for (int click = 0; click < 2; click++)
        {
            Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new("jab"))!, new(other)));
            Run(0.3f);
            Assert.AreEqual(before, _world.View.GetPlace(hero).Position);
        }
        Run(0.8f);
        Assert.AreNotEqual(before, _world.View.GetPlace(hero).Position);
        Assert.DoesNotContain("mend", Used);
    }

    [TestMethod]
    public void WhatCameBetweenIsNotReplacedByTheBrainThatPutItThere()
    {
        _mayReplace = static (world, order) => world.GetAttachedBy(order) != default;
        Start(Hack, Mend);
        (EntityId hero, _) = BeginAttack("jab", "mend");
        Switch(hero, "mend", isOn: true);
        Run(4);
        Assert.Contains("mend", Used);
        Assert.AreEqual("jab", Used[Used.IndexOf("mend") + 1]);
        Assert.IsTrue(_ended.TrueForAll(static reason => reason == EndReason.Finished));
    }

    [TestMethod]
    public void ABlowDoesNotCutTheReactionTimeShort()
    {
        Start(Hack, Guard.Replace("user.life_share > 0", "user.life_share < 1", StringComparison.Ordinal));
        RuleParameters[] rules = MakeRules(ByThemselves, "jab", "guard");
        EntityId hero = Create(0, 0, [.. rules[..^1], new Brain([ByThemselves]) { Period = 30, ReactionSeconds = 1 }]);
        EntityId enemy = CreateEnemy(1.4f);
        Switch(hero, "guard", isOn: true);
        Run(0.05f);
        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new("jab"))!, new(enemy)));
        Run(0.2f);
        _world.Request(_life.Harm, new Harm(hero, 10));
        _world.Request(_brains.Rethink, new Rethink(hero));
        Run(0.9f);
        Assert.Contains("jab", Used);
        Assert.DoesNotContain("guard", Used);
        Run(0.3f);
        Assert.Contains("guard", Used);
    }

    [TestMethod]
    public void AnImmediateOneComesDuringAWindUpAndInAWalkAndOneThatTakesTimeInNeither()
    {
        Start(Blow, Mend, Guard);
        EntityId hero = Create(0, 0, MakeRules(ByThemselves, "blow", "mend", "guard"));
        Switch(hero, "mend", isOn: true);
        _world.Attach(hero, new MoveTo(new Walk(new NavigationPlace(new Vector3(-12, 0, 0)), 4)));
        Run(1);
        Assert.IsEmpty(_used);
        Switch(hero, "guard", isOn: true);
        Run(0.2f);
        Assert.AreSequenceEqual(["guard"], Used);

        Switch(hero, "guard", isOn: false);
        Run(5);
        EntityId enemy = CreateEnemy(_world.View.GetPlace(hero).Position.X + 1.4f);
        Run(0.05f);
        _used.Clear();
        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new("blow"))!, new(enemy)));
        RunUntilUsing(hero, "blow");
        Switch(hero, "guard", isOn: true);
        Run(0.2f);
        Assert.AreSequenceEqual(["guard"], Used);
        Assert.IsTrue(IsUsing(hero, "blow"));
    }

    [TestMethod]
    public void AfterAnAbilityUsedOnceItIsNotUsedAgain()
    {
        Start(Bolt, Mend);
        EntityId hero = Create(0, 0, MakeRules(ByThemselves, "bolt", "mend"));
        EntityId enemy = CreateEnemy(5);
        Run(0.05f);
        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new("bolt"))!, new(enemy), isOnce: true));
        Switch(hero, "mend", isOn: true);
        Run(1.5f);
        Assert.AreSequenceEqual(["bolt", "mend"], Used);
        Assert.AreEqual(default, FindOrder(hero));
    }

    [TestMethod]
    public void ASwitchIsSavedAndOnlyWhatCanBeSwitchedIs()
    {
        Start(Jab, Mend, Guard);
        EntityId hero = Create(0, 0, MakeRules(ByThemselves, "jab", "mend"));
        Run(0.05f);
        Assert.AreEqual("ai:no-autocast", Refuse(hero, "jab", isOn: true));
        Assert.AreEqual("abilities:not_known", Refuse(hero, "guard", isOn: true));
        Switch(hero, "mend", isOn: true);
        Assert.AreEqual("ore:same-as-present", Refuse(hero, "mend", isOn: true));

        SaveAndLoad();
        Assert.IsTrue(_brains.Autocast.IsOn(_world.View, hero, _abilities.Find(new("mend"))!));
        Run(1.5f);
        Assert.AreSequenceEqual(["mend"], Used);
    }

    [TestMethod]
    [DataRow(""" "windUp": 6, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """)]
    [DataRow(""" "lasts": 6, "leaves": { "attach": { "rule": "note" }, "to": "user", "until": "action" } """)]
    public void AnImmediateOneComesAgainAndAgainDuringALongUse(string stage)
    {
        Start($$""" "id": "sing", "targets": "self", {{stage}} """, Guard.Replace("\"seconds\": 5", "\"seconds\": 1", StringComparison.Ordinal));
        EntityId hero = Create(0, 0, MakeRules(ByThemselves, "sing", "guard"));
        CreateEnemy(5);
        Switch(hero, "guard", isOn: true);
        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new("sing"))!, new(hero), isOnce: true));
        Run(5.5f);
        Assert.IsGreaterThan(3, Used.Count(static id => id == "guard"));
    }

    [TestMethod]
    public void BesideAStickOnlyAnImmediateOneComes()
    {
        Start(Mend, Guard.Replace("user.life_share > 0", "user.life_share < 1", StringComparison.Ordinal));
        EntityId hero = Create(0, 0, MakeRules(ByThemselves, "mend", "guard"));
        CreateEnemy(5);
        PlayerOrders orders = new();
        orders.Begin(_world);
        Assert.IsNull(orders.Give(_orders.Steer, hero, new SteerOrder(MathF.PI, 0.5f), new OrderGiving(Press: OrderPress.Pressed)).Refusal);
        Switch(hero, "mend", isOn: true);
        Switch(hero, "guard", isOn: true);
        Run(1.5f);
        Assert.IsEmpty(_used);
        _world.Request(_life.Harm, new Harm(hero, 1));
        Run(1.5f);
        Assert.IsTrue(IsSteering(hero));
        Assert.AreSequenceEqual(["guard"], Used);
        Assert.IsNull(Assert.ContainsSingle(_brains.Explain(_world.View, hero)!.Answers).Order);
    }

    private List<string> Used => [.. _used.Select(static use => use.Ability)];

    private (EntityId Hero, EntityId Enemy) BeginAttack(params string[] abilities)
    {
        EntityId hero = Create(0, 0, MakeRules(ByThemselves, abilities));
        EntityId enemy = CreateEnemy(1.4f);
        Run(0.05f);
        Assert.IsNull(_abilities.Use(_world, hero, _abilities.Find(new(abilities[0]))!, new(enemy)));
        return (hero, enemy);
    }

    private void Switch(EntityId who, string ability, bool isOn) => Assert.IsNull(Refuse(who, ability, isOn));

    private string? Refuse(EntityId who, string ability, bool isOn)
    {
        _world.TryRequest(_brains.Autocast.Set, new SetAutocast(who, new(ability), isOn), out _, out Refusal? refusal);
        return refusal?.Kind.ToString();
    }

    private bool IsUsing(EntityId who, string ability) =>
        Abilities.TryGetProgress(_world.View, who, out AbilityProgress progress) && progress.Ability == new DefinitionId(ability) && progress.Stage == AbilityStage.WindUp;

    private void RunUntilUsing(EntityId who, string ability)
    {
        for (int step = 0; step < 100 && !IsUsing(who, ability); step++)
        {
            Run(0.05f);
        }
        Assert.IsTrue(IsUsing(who, ability));
    }
}
