// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Triggers;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.TimeOfDay;

namespace Ore.Narrative.Tests.Triggers;

[TestClass]
public sealed class ClockTriggersTests
{
    private const int StepsPerHour = 25;

    private readonly record struct Said(EntityId World, string Text);

    private sealed record Glows : RuleParameters;

    private sealed class GlowsRule : Rule<Glows>;

    private readonly List<string> _told = [];
    private WorldClock _clock = null!;
    private LevelTriggers _triggers = null!;
    private Levels _levels = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;

    [TestMethod]
    public void AnHourFiresEachDayInItsStep()
    {
        Start(Says("noon", """ "on": [{ "hour": 12 }] """), Says("late", """ "on": [{ "hour": 12 }], "when": "day >= 2" """));
        Step((4 * StepsPerHour) - 3);
        AssertTold();
        Step();
        AssertTold("noon");
        Step(24 * StepsPerHour);
        AssertTold("late", "noon");
    }

    [TestMethod]
    public void AJumpOverThreeDaysFiresEachOnceInOrderAndShowsOnlyTheLastPart()
    {
        Start(
            Says("a_evening", """ "on": [{ "hour": 19 }] """),
            Says("b_night", """ "on": [{ "hour": 21.5 }] """),
            Says("c_morning", """ "on": [{ "hour": 7 }] """),
            Says("d_midnight", """ "on": [{ "hour": 0 }] """),
            Says("in_the_dark", """ "when": "day_part == night" """),
            Says("in_the_evening", """ "when": "day_part == evening" """),
            """{ "id": "sleep", "when": "day == 1", "do": [{ "command": "pass_time", "hours": 84 }] }""");
        Step(10);

        Assert.AreEqual(4, _clock.Read(_world.View).Day);
        AssertTold("in_the_evening", "b_night", "d_midnight", "c_morning", "a_evening");
    }

    [TestMethod]
    public void ManyWhoWaitForHoursAreSpreadOverTheStepsAfterAJump()
    {
        Start([.. Enumerable.Range(0, 100).Select(static index => Says($"t{index}", string.Create(CultureInfo.InvariantCulture, $$""" "on": [{ "hour": {{index * 0.2}} }] """)))]);
        _world.Request(_clock.Turn, new TurnClock(_world.Entity, Runs: false));
        _world.Request(_clock.Pass, new PassTime(_world.Entity) { Hours = 72 });
        int most = 0;
        for (int step = 0; step < 8; step++)
        {
            int before = _told.Count;
            Step();
            most = Math.Max(most, _told.Count - before);
        }
        Assert.HasCount(100, _told.Distinct());
        Assert.HasCount(100, _told);
        Assert.AreEqual(32, most);
    }

    [TestMethod]
    public void APartOfTheDayWakesATriggerAndARuleInItsStepAlsoWhenTheHourIsSet()
    {
        Start(Says("night", """ "when": "day_part == night" """), Says("nine", """ "on": [{ "hour": 21 }] """));
        Assert.IsTrue(_world.View.TryFind(new("lamp"), out EntityId lamp));
        List<EntityId> found = [];
        _world.View.FindRules<Glows>(found);
        EntityId glows = found.Single();
        Step((13 * StepsPerHour) - 3);
        Assert.IsFalse(_world.View.IsAwake(glows));
        AssertTold();
        Step();
        Assert.IsTrue(_world.View.IsAwake(glows));
        AssertTold("night", "nine");

        _world.Request(_clock.Set, new SetHour(_world.Entity, 12));
        Step();
        Assert.IsFalse(_world.View.IsAwake(glows));
        _world.Request(_clock.Set, new SetHour(_world.Entity, 22));
        Step(5);
        AssertTold("night");
        Assert.IsTrue(_world.View.IsAwake(glows));
    }

    [TestMethod]
    public void WhatHasFiredStaysSoAfterALoadAndWhatWasStillDueFires()
    {
        Start(Says("nine", """ "on": [{ "hour": 9 }], "times": 1 """), Says("ten", """ "on": [{ "hour": 10 }] """));
        Step(StepsPerHour);
        AssertTold("nine");
        Assert.IsTrue(_world.TryRequest(_clock.Pass, new PassTime(_world.Entity) { Hours = 24 }, out _, out _));
        _world.TrySettle();

        World world = WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson()).CreateWorld(_schema);
        _levels.Create(world, "yard");
        Take(world);
        Step(5);
        AssertTold("ten");
        Assert.AreEqual(2, _world.View.GetFact(_clock.Day));
    }

    [TestMethod]
    public void AnHourWithoutAClockOrOutsideOfADayIsAProblem()
    {
        Assert.Contains("have no clock", Build(hasClock: false, Says("a", """ "on": [{ "hour": 12 }] """)).Single().Message);
        Assert.Contains("from 0 to below 24", Build(hasClock: true, Says("a", """ "on": [{ "hour": 24 }] """)).Single().Message);
        Assert.Contains("Nobody sets this trigger off", Build(hasClock: true, """{ "id": "a", "on": [{ "hour": 1 }], "do": [{ "command": "signal", "thing": "lamp", "by": "activator" }] }""").Single().Message);
        Assert.Contains("'hours' is above 0", Build(hasClock: true, """{ "id": "a", "when": "day == 2", "do": [{ "command": "pass_time", "hours": -1 }] }""").Single().Message);
    }

    private static string Says(string id, string when) => $$"""{ "id": "{{id}}", {{when}}, "do": [{ "command": "say", "text": "{{id}}" }] }""";

    private IReadOnlyList<ContentProblem> Build(bool hasClock, params string[] triggers)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = hasClock ? """[{ "id": "lamp", "rules": { "glows": { "rule": "glows", "while": "day_part == night" } } }]""" : """[{ "id": "lamp" }]""",
            ["levels/yard.json"] = """[{ "id": "lamp", "what": "lamp", "at": [0, 0, 0] }]""",
            ["triggers/all.json"] = $"[{string.Join(",\n", triggers)}]",
        });
        setup.Rules.AddRule("glows", 1, new GlowsRule());
        TellOperation<Said> say = new(static said => said.World);
        setup.Rules.AddOperation("say", say);
        setup.Commands.Add("say", [CommandParameter.Text("text")], say, static call => new Said(call.World.Entity, call.GetText("text")));
        // An hour has 25 steps.
        _clock = hasClock ? setup.AddWorldClock(new ClockOptions
        {
            MinutesPerDay = 1,
            StartsAt = 8,
            Parts = [new("morning", 6), new("day", 10), new("evening", 19), new("night", 21)],
        }) : null!;
        // An hour of somebody else, for which no trigger waits.
        _clock?.AddHour(8.5f);
        _levels = setup.AddLevels(setup.AddEntities(new EntityOptions()));
        _triggers = setup.AddTriggers(new TriggerOptions { Levels = _levels, Clock = _clock });
        return setup.TryBuild(out _schema!, out IReadOnlyList<ContentProblem> problems) ? [] : problems;
    }

    // The triggers have begun after two steps.
    private void Start(params string[] triggers)
    {
        IReadOnlyList<ContentProblem> problems = Build(hasClock: true, triggers);
        Assert.IsEmpty(problems, string.Join('\n', problems));
        World world = new(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _levels.Create(world, "yard");
        Take(world);
        Step(2);
    }

    private void Take(World world)
    {
        _world = world;
        _world.Events.Listen<Said>(told => _told.Add(told.Event.Text));
        _triggers.Begin(_world);
        _clock.Begin(_world);
    }

    private void Step(int count = 1)
    {
        for (; count > 0; count--)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }
}
