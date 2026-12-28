// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Abilities;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

// An ability that another one breaks off by its marks.
public sealed partial class AbilityTests
{
    private const string Swing = Blow + """, "marks": ["attack"], "endedBy": ["spell"]""";

    private const string Hex = """
        "id": "hex", "marks": ["spell"], "endedBy": ["attack"], "targets": "enemy", "range": { "most": 8 }, "costs": { "mana": 20 }, "cooldown": { "seconds": 9 },
        "windUp": 0.4, "recovery": 0.4, "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 1 }] } }]
        """;

    private const string Blight = """
        "id": "blight", "marks": ["spell"], "targets": "enemy", "range": { "most": 8 }, "windUp": 0.4, "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 1 }] } }]
        """;

    [TestMethod]
    [DataRow("wind-up", "started blow", "")]
    [DataRow("wind-up that no walk ends", "started blow", ", \"moveEnds\": false")]
    [DataRow("wind-up in which a walk waits", "started blow", ", \"moveEndsUntil\": 0")]
    [DataRow("lasts", "used blow", ", \"lasts\": 2, \"leaves\": { \"attach\": { \"rule\": \"note\" }, \"to\": \"user\", \"until\": \"action\" }")]
    [DataRow("recovery", "used blow", "")]
    public void AnAbilityWithAMarkThatItNamesEndsItForGoodAndBeginsAtOnce(string stage, string from, string with)
    {
        Start(enemyAt: 2, Swing + with, Hex);
        Use("blow");
        RunUntil(from);
        Run(1);
        _told.Clear();

        Assert.IsNull(Use("hex"), stage);
        Run(1);
        AssertTold("ended blow: Cancelled", "started hex");
        Run(30);
        AssertTold("used hex", "harmed by hex", "ended hex: Finished");
        Assert.AreEqual(30, Mana);
    }

    [TestMethod]
    public void AnAbilityWithAMarkThatItNamesEndsTheRunToo()
    {
        Start(enemyAt: 7, Swing.Replace("\"most\": 1 }, \"takesPlace\": true", "\"most\": 7 }, \"runsIn\": { \"speed\": 5, \"to\": 1 }", StringComparison.Ordinal), Hex);
        Use("blow");
        Run(3);
        Assert.IsGreaterThan(0.5f, View.GetPlace(_user).Position.X);
        Assert.IsNull(Use("hex"));
        Run(1);

        AssertTold("started hex");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OneOutOfReachEndsItAndGoesThereUnlessItTakesNoStep(bool isInPlace)
    {
        Start(enemyAt: 2, Swing, Hex);
        AbilityTarget far = new(Create(12));
        Use("blow");
        RunUntil("started blow");
        PlayerOrders orders = new();
        orders.Begin(_world);
        Refusal? why = isInPlace ? Order(orders, "hex", far).Refusal : _abilities.Use(_world, _user, Find("hex"), far);

        Assert.AreEqual(isInPlace ? AbilityReasons.TooFar : null, why?.Kind);
        RunUntil(isInPlace ? "used blow" : "started hex");
        AssertTold(["started blow", .. (string[])(isInPlace ? ["used blow", "harmed by blow"] : ["ended blow: Cancelled", "started hex"])]);
        Assert.AreEqual(isInPlace ? 0 : 4, View.GetPlace(_user).Position.X, 1.2f);
    }

    [TestMethod]
    public void OneThatPaysBeforeItsRunPaysOnceWhenItEndsAnother()
    {
        Start(enemyAt: 1.4f, Swing, Hex + """, "runsIn": { "speed": 5, "to": 1 }, "paysAt": "start" """);
        Use("blow");
        RunUntil("started blow");
        Use("hex");
        RunUntil("used hex");

        AssertTold("started blow", "ended blow: Cancelled", "started hex", "used hex", "harmed by hex");
        Assert.AreEqual(30, Mana);
    }

    [TestMethod]
    [DataRow("another mark", null)]
    [DataRow("the same ability at another", null)]
    [DataRow("cooling down", "abilities:cooling_down")]
    [DataRow("too expensive", "abilities:too_expensive")]
    public void AnyOtherOrOneThatCannotBeginLeavesItAlone(string what, string? refused)
    {
        Start(enemyAt: 2, Swing.Replace("[\"spell\"]", "[\"spell\", \"attack\"]", StringComparison.Ordinal), Hex, Crush + """, "marks": ["attack"], "endedBy": ["spell"]""", Smite);
        EntityId other = Create(-1.5f);
        if (what == "cooling down")
        {
            Use("hex");
            RunUntil("ended hex: Finished");
            _told.Clear();
        }
        Use("blow");
        RunUntil("started blow");
        if (what == "too expensive")
        {
            _world.ChangeAmount(new(_user, _mana, -40));
            _world.Land();
        }
        string next = what switch { "another mark" => "smite", "the same ability at another" => "blow", _ => "hex" };

        Assert.AreEqual(refused, _abilities.Use(_world, _user, Find(next), new(next == "smite" ? _enemy : other))?.Kind.Value);
        RunUntil("ended blow: Finished");
        Assert.AreSequenceEqual(["started blow", "used blow", "harmed by blow", "ended blow: Finished"], _told.Take(4));
    }

    [TestMethod]
    [DataRow("effect", 50)]
    [DataRow("start", 30)]
    public void WhatIsBrokenOffBeforeItsEffectIsPaidForOnlyFromTheStart(string paysAt, double left)
    {
        Start(enemyAt: 1.4f, Swing, Hex + $", \"paysAt\": \"{paysAt}\"", Blight);
        Use("hex");
        RunUntil("started hex");
        Use("blight");
        Use("blow");
        Run(20);

        Assert.AreSequenceEqual(["started hex", "ended hex: Cancelled", "started blow"], _told.Take(3));
        Assert.DoesNotContain("started blight", _told);
        Assert.AreEqual(left, Mana);
    }

    [TestMethod]
    public void AnAbilityThatRepeatsGoesOnAfterAUseThatComesInBetween()
    {
        Start(enemyAt: 2, Swing, Hex);
        Use("blow");
        RunUntil("used blow");
        _told.Clear();
        _world.Attach(new Attach(_user, Simulation.Abilities.Abilities.MakeOrder(Find("hex"), new(_enemy)) with { IsAutocast = true, InPlace = true }) { Placing = Placing.InFront });
        RunUntil("used blow");

        AssertTold("ended blow: Cancelled", "started hex", "used hex", "harmed by hex", "ended hex: Finished", "started blow", "used blow", "harmed by blow");
    }

    [TestMethod]
    [DataRow(1, 0.5f, true)]
    [DataRow(1, 0, true)]
    [DataRow(2, 0.5f, false)]
    public void OneThatChangesTheSetFirstEndsItIfItCanBeginWithThatSet(int set, float seconds, bool ends)
    {
        _switchSeconds = seconds;
        Start(enemyAt: 2, Swing, Bash + """, "marks": ["spell"]""", Crush + """, "marks": ["attack"]""");
        _user = MakeFighter();
        Run(1);
        Use("blow");
        RunUntil("started blow");

        Assert.AreEqual(ends, UseWithSet("bash", set) is null);
        RunUntil(ends ? "used bash" : "used blow");
        Assert.AreEqual(ends, _told.Contains("ended blow: Cancelled"));
    }

    [TestMethod]
    public void AReactionIsEndedTooAndOtherwiseTheNextWaitsForIt()
    {
        Start(enemyAt: 2, Swing, Hex, Thorns.Replace("\"thorns\"", "\"riposte\", \"windUp\": 0.3, \"recovery\": 0.3, \"endedBy\": [\"spell\"]", StringComparison.Ordinal));
        _world.Attach(_user, new KnownAbilities([new(Find("riposte"))]));
        Strike(_user, _enemy);
        RunUntil("started riposte");
        _told.Clear();
        Use("hex");
        Run(1);

        AssertTold("ended riposte: Cancelled", "started hex");
    }

    [TestMethod]
    [DataRow("\"endedBy\": [\"ghost\"]", "No other ability that takes its turn in the orders has the mark 'ghost', so none ends it.")]
    [DataRow("\"endedBy\": [\"own\"]", "No other ability that takes its turn in the orders has the mark 'own', so none ends it.")]
    [DataRow("\"endedBy\": [\"quick\"]", "No other ability that takes its turn in the orders has the mark 'quick', so none ends it.")]
    [DataRow("\"endedBy\": [\"spell\"], \"isImmediate\": true", "An immediate use takes no time and moves nobody, so it goes without 'endedBy'.")]
    public void AMarkThatEndsNothingIsAFault(string with, string message) =>
        Assert.Contains(message, Assert.ContainsSingle(Build($$"""
            "id": "shout", "marks": ["own"], "targets": "self", {{with}}, "do": [{ "attach": { "rule": "note" }, "to": "user" }]
            """, Sip + """, "marks": ["quick"]""", Blight)).Message);
}
