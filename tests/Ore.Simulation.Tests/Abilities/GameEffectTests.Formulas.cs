// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class GameEffectTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFormulaWithoutAFiniteNumberLeavesTheCommandOutAndIsAnError(bool isShot)
    {
        const string Effects = """[{ "command": "wound", "who": "target", "amount": "10 / user.power" }, { "command": "wound", "who": "target", "amount": "5 - 10 * target.power" }, { "command": "wound", "who": "target", "amount": 7 }]""";
        Start(isShot ? $"{Arrow}, \"onHit\": {Effects}" : $$""" "targets": "enemy", "range": { "most": 15 }, "do": {{Effects}} """);
        EntityId enemy = Create(10);
        (_power[_user], _power[enemy]) = (0, 1);

        Use(new(enemy));
        List<string> errors = [];
        for (int step = 0; step < 12; step++)
        {
            Run(1, throws: false);
            errors.AddRange(_world.Errors.Select(static error => error.Exception.Message));
        }

        Assert.AreEqual(93, LifeOf(enemy), "one below the least counts as 0, and what comes after goes on");
        Assert.Contains("'10 / user.power', gives no finite number", Assert.ContainsSingle(errors.Distinct()));
    }

    [TestMethod]
    [DataRow("", 95)]
    [DataRow(", \"times\": \"1 + user.power\"", 85)]
    public void AFormulaCanBeLeftOutWhereTheCommandAllowsIt(string times, double left)
    {
        Start($$""" "targets": "enemy", "range": { "most": 15 }, "do": [{ "command": "wound", "who": "target", "amount": 5{{times}} }] """);
        EntityId enemy = Create(10);
        _power[_user] = 2;

        Use(new(enemy));
        Run(2);

        Assert.AreEqual(left, LifeOf(enemy));
    }

    [TestMethod]
    public void AFormulaCanNameADefinition()
    {
        Start("""
            "targets": "enemy", "range": { "most": 15 }, "do": [{ "command": "harm", "who": "target", "amount": "10 * speed_of(arrow)" }]
            """);
        EntityId enemy = Create(10);

        Use(new(enemy));
        Run(2);

        Assert.AreEqual(0, LifeOf(enemy));
    }

    [TestMethod]
    [DataRow("""{ "when": "stranger.power > 1", "command": "wound", "who": "target", "amount": 5 }""", "'stranger.power' in 'when'")]
    [DataRow("""{ "chance": "stranger.power", "attach": { "rule": "ore:harm-over-time", "amount": 5 }, "to": "target" }""", "'stranger.power' in 'chance'")]
    [DataRow("""{ "command": "wound", "who": "target", "amount": "stranger.power" }""", "'stranger.power' in 'amount'")]
    [DataRow("""{ "strike": { "harm": [{ "least": 5 }], "push": "stranger.power" } }""", "'stranger.power' in 'push'")]
    public void WhatReadsSomebodyWhomAnAbilityDoesNotHaveIsNamed(string effect, string reader) =>
        Assert.Contains($"'stranger', which {reader} reads, only", Assert.ContainsSingle(Build($"{Near} \"do\": [{effect}]")).Message);

    [TestMethod]
    [DataRow("\"command\": \"put\", \"who\": \"user\", \"at\": \"middle\"", "'middle' is known only in the 'do' of an area")]
    [DataRow("\"command\": \"wound\", \"who\": \"user\", \"amount\": \"5 +\"", "a number of at least 0 or a formula")]
    [DataRow("\"command\": \"wound\", \"who\": \"user\", \"amount\": -5", "a number of at least 0 or a formula")]
    [DataRow("\"command\": \"wound\", \"who\": \"user\", \"amount\": \"stranger.power\"", "'stranger'")]
    [DataRow("\"command\": \"wound\", \"who\": \"user\", \"amount\": \"target.power\"", "only for points")]
    [DataRow("\"command\": \"wound\", \"who\": \"user\", \"amount\": \"speed_of(bullet)\"", "'bullet'")]
    public void AWrongPlaceOrFormulaIsAProblem(string effect, string message) =>
        Assert.Contains(message, Assert.ContainsSingle(Build($$""" "targets": "point", "range": { "most": 5 }, "do": [{ {{effect}} }] """)).Message);

    [TestMethod]
    [DataRow("\"needs\": [{ \"if\": \"distance(user, point) < 5\", \"reason\": \"far\" }], \"do\": [{ \"command\": \"wound\", \"who\": \"user\", \"amount\": 1 }]", "read only in 'distance'")]
    [DataRow("\"do\": [{ \"area\": { \"sphere\": \"distance(user, point)\", \"counts\": \"enemy\", \"do\": [{ \"command\": \"wound\", \"who\": \"target\", \"amount\": 1 }] } }]", "can read only the 'user'")]
    [DataRow("\"do\": [{ \"harms\": { \"amount\": 5 }, \"over\": 1, \"to\": \"point\" }]", "read only in 'distance'")]
    public void ThePointIsKnownOnlyToTheEffectsOfAnAbilityAndIsNobody(string members, string message) =>
        Assert.Contains(message, Assert.ContainsSingle(Build($$""" "targets": "point", "range": { "most": 5 }, {{members}} """)).Message);
}
