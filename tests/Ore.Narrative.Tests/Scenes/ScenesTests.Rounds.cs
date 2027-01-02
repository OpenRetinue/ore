// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Narrative.Tests.Scenes;

/// <content>Lines that wait for each other, and steps that repeat.</content>
public sealed partial class ScenesTests
{
    // Lines before and behind the one that says a moment go on in the same step, and whoever is still at something stops.
    [TestMethod]
    public void LinesWaitForEachOthersMoments()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [{ "all": [
              { "steps": [{ "wait": 0.3 }, { "moment": "begun" }, { "wait": 0.5 }, { "moment": "seated" }, { "untilMoment": "eaten" }, { "command": "say", "text": "end" }] },
              { "steps": [{ "untilMoment": "begun" }, { "command": "walk", "who": "captain", "to": "left", "speed": 20 },
                { "attach": { "rule": "safe" }, "to": "captain", "untilMoment": "boils" }, { "command": "count_safe" }] },
              { "steps": [{ "untilMoment": "begun" }, { "command": "walk", "who": "guard", "to": "left", "speed": 1, "untilMoment": "seated" }, { "command": "count_walks" }] },
              { "steps": [{ "wait": 1.5 }, { "moment": "boils" }, { "command": "say", "text": "boils" }] },
              { "steps": [{ "untilMoment": "boils" }, { "untilMoment": "begun" }, { "command": "say", "text": "eats" }, { "moment": "eaten" }] }
            ] }] }
            """);
        Play("a");
        Run(12);
        AssertTold("0 walks");
        Assert.AreEqual(1, CountSafe());
        Assert.AreEqual(-5, X("captain"), 0.1f);
        Assert.AreEqual(9.5f, X("guard"), 0.2f);
        while (_told.Count == 0)
        {
            Run(1);
        }

        _told.Sort(StringComparer.Ordinal);
        AssertTold("0 safe", "a Finished", "boils", "eats", "end");
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void TwoWalkTheirRoundsTogetherAndWaitForEachOtherAnewInEach()
    {
        Start("""
            { "id": "a", "takesCamera": "captain", "roles": { "captain": {}, "guard": {} }, "steps": [{ "repeat": [
              { "all": [
                { "steps": [{ "command": "walk", "who": "captain", "to": [-9, 0, 0], "speed": 10 }, { "untilMoment": "there" }, { "command": "say", "text": "captain" },
                  { "command": "walk", "who": "captain", "to": [-10, 0, 0], "speed": 10 }, { "moment": "back" }] },
                { "steps": [{ "moment": "off" }, { "command": "walk", "who": "guard", "to": [8, 0, 0], "speed": "moment(off) ? 10 : 9" }, { "command": "say", "text": "guard" }, { "moment": "there" },
                  { "untilMoment": "back" }, { "command": "walk", "who": "guard", "to": [10, 0, 0], "speed": 10 }] }
              ] },
              { "look": "captain", "flight": { "seconds": 0.5 }, "seconds": 0.2 }, { "look": "guard", "flight": { "seconds": 0.5 }, "seconds": 0.2 },
              { "command": "say", "text": "round" }] }] }
            """);
        Play("a");
        int first = SizeAfterRound();
        for (int round = 2; round <= 50; round++)
        {
            SizeAfterRound();
        }
        World other = Load(Save());
        int last = 0;
        for (int round = 51; round <= 100; round++)
        {
            last = SizeAfterRound();
        }
        while (other.Tick < _world.Tick)
        {
            other.Step();
        }

        Assert.IsLessThan(1.05f * first, last);
        Assert.AreSequenceEqual(Save(), Save(other));
        Assert.IsEmpty(_warnings);

        int SizeAfterRound()
        {
            for (int steps = 0; !_told.Contains("round"); steps++)
            {
                Assert.IsLessThan(10 * TicksPerSecond, steps, "It never came.");
                _world.Step();
                _world.Events.Deliver();
            }
            AssertTold("guard", "captain", "round");
            Assert.AreEqual(-10, X("captain"), 0.1f);
            Assert.AreEqual(10, X("guard"), 0.1f);
            return Save().Length;
        }
    }

    [TestMethod]
    public void WhatARoundGivesEndsWithItAndWhatFailsInEachIsReportedOnce()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": {} }, "takesControl": "activator", "steps": [
              { "repeat": [{ "wait": 0.1 }], "while": "ready" },
              { "repeat": [
                { "all": [{ "attach": { "rule": "safe" }, "to": "captain" }, { "attach": { "rule": "safe" }, "to": "controlled" }, { "command": "hide", "who": "lever" }] },
                { "until": "late", "within": 0.2 }, { "command": "count_safe" }], "while": "not ready" },
              { "command": "count_safe" }] }
            """);
        Play("a");
        RunUntil(() => _told.Count == 3);
        Run(1);
        List<EntityId> hidden = [];
        _world.View.FindRules(Find("lever"), hidden);
        Assert.HasCount(1, hidden);
        _world.SetFact(new SetFact(_names["ready"], 1));
        RunUntil(() => _told.Contains("a Finished"));

        AssertTold("3 safe", "3 safe", "3 safe", "3 safe", "0 safe", "a Finished");
        _world.View.FindRules(Find("lever"), hidden);
        Assert.IsEmpty(hidden);
        Assert.Contains("steps[1].repeat[1]: it took too long", Assert.ContainsSingle(_warnings));
    }

    [TestMethod]
    public void RoundWaitsForASignalOfItsOwnAndOneThatTakesNoTimeIsDoneOnceInEachStep()
    {
        Start("""
            { "id": "a", "roles": { "activator": {} }, "steps": [
              { "first": [{ "repeat": [{ "signal": "lever", "noLimit": true }, { "command": "say", "text": "pulled" }] }, { "until": "ready", "noLimit": true }] },
              { "signal": "lever" },
              { "repeat": [{ "sets": [{ "fact": "activator.mood", "add": 1 }] }], "while": "activator.mood < 5" }] }
            """);
        Play("a");
        Run(3);
        Pull();
        Run(5);
        AssertTold("pulled");
        Pull();
        Run(5);
        AssertTold("pulled");

        _world.SetFact(new SetFact(_names["ready"], 1));
        RunUntil(() => Mood() > 0);
        for (int mood = 1; mood <= 5; mood++)
        {
            Assert.AreEqual(mood, Mood());
            Run(1);
        }
        AssertTold("a Finished");

        float Mood() => _world.View.GetFact(_names["mood"], _hero);
    }

    [TestMethod]
    public void ASignalThatCanWaitIsGivenAlsoInAGameWithoutTriggers()
    {
        Start("""
            { "id": "a", "steps": [
              { "command": "signal", "thing": "lever", "by": "captain", "whenAwake": true },
              { "signal": "lever", "within": 0.5 }, { "command": "say", "text": "heard" }] }
            """);
        Play("a");
        Run(10);
        AssertTold("heard", "a Finished");
    }

    [TestMethod]
    public void MomentOfTheRoundBeforeIsGoneInTheNextButForWhile()
    {
        Start("""
            { "id": "a", "steps": [
              { "repeat": [{ "if": "moment(said)", "then": [{ "command": "say", "text": "old" }] }, { "moment": "said" }, { "command": "say", "text": "round" }], "while": "not (moment(said) and ready)" }] }
            """);
        Play("a");
        Run(3);
        _world.SetFact(new SetFact(_names["ready"], 1));
        Run(2);
        AssertTold("round", "round", "round", "a Finished");
    }

    [TestMethod]
    public void ConditionAsksWhetherAMomentIsThereYet()
    {
        const string Scene = """
            { "id": "by_trigger", "steps": [{ "command": "say", "text": "early", "when": "moment(rung)" }, { "all": [
              { "steps": [{ "wait": 0.5 }, { "moment": "rung" }, { "if": "moment(rung)", "then": [{ "command": "say", "text": "at once" }] }] },
              { "steps": [{ "until": "moment(rung)" }, { "command": "say", "text": "heard" }] }
            ] }] }
            """;
        Start(Scene);
        for (int play = 0; play < 2; play++)
        {
            Play("by_trigger");
            Run(4);
            AssertTold();
            Run(5);
            AssertTold("at once", "heard", "by_trigger Finished");
        }

        _whenOfTrigger = "moment(rung)";
        Assert.Contains("A trigger has nobody with the role 'scene of moment'", Assert.ContainsSingle(Declare(Scene)).Message);
    }

    [TestMethod]
    public void CommandUntilAMomentHasNoLimitAndIsReportedOnceItHasWaitedLongUnlessThatIsMeant()
    {
        Start("""
            { "id": "a", "steps": [{ "first": [{ "wait": 0.1 }, { "untilMoment": "x" }] },
              { "all": [{ "command": "ring", "bell": "lever", "untilMoment": "x" },
                { "steps": [{ "untilMoment": "y", "noLimit": true }, { "wait": 250 }, { "moment": "x" }] }, { "steps": [{ "wait": 0.5 }, { "moment": "y" }] },
                { "first": [{ "repeat": [{ "signal": "lever", "noLimit": true, "noReport": true }] }, { "command": "ring", "bell": "lever", "untilMoment": "x", "noReport": true }] }] }] }
            """);
        Play("a");
        for (int step = 0; step < 2510; step++)
        {
            _world.Step();
            if (step == 1190)
            {
                Assert.IsEmpty(_warnings);
            }
        }

        _world.Events.Deliver();
        AssertTold("a Finished");
        Assert.Contains("steps[1].all[0], 'ring' (lever): it has waited 120 s for the moment 'x', and has no limit", Assert.ContainsSingle(_warnings));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ARoundGoesOnAfterAnotherSceneAndOnlyAnOrderInItsPlaceIsAWarning(bool isScene)
    {
        Start("""
            { "id": "a", "roles": { "guard": { "held": false } }, "steps": [{ "repeat": [
              { "hold": "guard", "noLimit": true }, { "release": "guard" }, { "command": "walk", "who": "guard", "to": "right", "speed": 1, "noLimit": true },
              { "hold": "guard", "noLimit": true }, { "release": "guard" }, { "command": "walk", "who": "guard", "to": "left", "speed": 1, "noLimit": true }
            ] }] },
            { "id": "b", "roles": { "guard": {} }, "steps": [{ "wait": 1 }] }
            """);
        Play("a");
        Run(10);
        float walked = X("guard");
        if (isScene)
        {
            Play("b");
            Run(5);
            float stands = X("guard");
            Run(3);
            Assert.AreEqual(stands, X("guard"), 1e-3f);
        }
        else
        {
            _world.Attach(Find("guard"), new MoveTo(new Walk(new NavigationPlace(new Vector3(walked, 0, -8)), 1)));
        }
        Run(20);
        Assert.IsLessThan(walked, X("guard"), "it goes on with the next way");
        Assert.EndsWith(isScene ? "whoever does it is in another scene." : "another order took its place.", Assert.ContainsSingle(isScene ? _notes : _warnings));
        Assert.IsEmpty(isScene ? _warnings : _notes);
    }

    // Each step of these tests also goes through a full save. The hero has no name.
    [TestMethod]
    public void ARoundThatWaitsGoesOnWhereItWasOnceSomebodyIsBack()
    {
        Start("""
            { "id": "a", "whileAway": "waits", "roles": { "activator": {}, "captain": {}, "guard": {} }, "steps": [
                { "attach": { "rule": "safe" }, "to": "captain" }, { "command": "hide", "who": "lever" },
                { "repeat": [{ "command": "say", "text": "goes" }, { "command": "walk", "who": "guard", "to": "right", "speed": 1 }, { "command": "say", "text": "there" }, { "wait": 20 }] }],
              "afterwards": [{ "command": "say", "text": "after" }] }
            """);
        Play("a", _hero);
        Run(20);
        AssertTold("goes");
        float reached = X("guard");
        _world.Leave(Find("guard"));
        Run(100);

        AssertTold();
        Assert.IsTrue(LevelScenes.IsOn(_world.View, new("a")));
        Assert.AreEqual(LevelScenes.IsOnAlready, _world.Check(new Attach(_world.Entity, new PlayScene(new("a")))));
        Assert.AreEqual((0, false, true), (CountSafe(), _world.View.IsHidden(Find("lever")), _world.View.GetClaims(Find("captain"), _scenes.Holds).IsEmpty));
        Assert.AreEqual(0, _scenes.CountOf(_world.View, new("a")));

        _world.Return(Find("guard"));
        Run(1);
        Assert.AreEqual(reached, X("guard"), 0.1f);
        RunUntil(() => _told.Count > 0);
        AssertTold("there");
        Assert.AreEqual(5, X("guard"), 0.1f);
        Assert.AreEqual((1, true), (CountSafe(), _world.View.IsHidden(Find("lever"))));
        Assert.IsEmpty(_warnings);
    }

    // They go away before a step is about them, or during it.
    [TestMethod]
    [DataRow("""{ "hold": "guard" }""", 2)]
    [DataRow("""{ "command": "walk", "who": "guard", "to": "right", "speed": 1 }""", 2)]
    [DataRow("""{ "command": "walk", "who": "guard", "to": "right", "speed": 1 }""", 15)]
    public void ASceneWaitsForWhoeverItHasLetGoOnceAStepIsAboutThem(string step, int steps)
    {
        Start($$"""
            { "id": "a", "whileAway": "waits", "roles": { "captain": {}, "guard": {} }, "steps": [{ "release": "guard" }, { "wait": 0.5 }, { "command": "say", "text": "free" }, {{step}}, { "command": "say", "text": "then" }] }
            """);
        Play("a", default);
        Run(steps);
        _world.Leave(Find("guard"));
        Run(40);
        AssertTold("free");
        _world.Return(Find("guard"));
        RunUntil(() => _told.Count == 2);

        AssertTold("then", "a Finished");
        Assert.AreEqual(step.Contains("walk") ? 5 : 10, X("guard"), 0.1f);
        Assert.IsEmpty(_warnings);
    }

    // What begins in the same moment as the step that waits goes on with it.
    [TestMethod]
    [DataRow("""{ "all": [{ "command": "walk", "who": "guard", "to": "right", "speed": 10 }, { "steps": [{ "wait": 0.2 }, { "command": "say", "text": "other" }] }] }""")]
    [DataRow("""{ "timeline": { "seconds": 1, "entries": [{ "time": 0, "command": "walk", "who": "guard", "to": "right", "speed": 10 }, { "time": 0, "command": "say", "text": "other" }] } }""")]
    public void ASceneThatWaitsLosesNothingOfTheSameMoment(string step)
    {
        Start($$"""
            { "id": "a", "whileAway": "waits", "roles": { "captain": {}, "guard": {} }, "steps": [{ "release": "guard" }, { "wait": 0.5 }, { "lamp": { "name": "glow", "at": [1, 0, 0] } },
              {{step}}, { "command": "say", "text": "then" }, { "wait": 1 }] }
            """);
        Play("a", default);
        Run(2);
        _world.Leave(Find("guard"));
        Run(30);
        _world.Return(Find("guard"));
        RunUntil(() => _told.Contains("then"));

        AssertTold("other", "then");
        List<SceneLamp> lamps = [];
        _scenes.FindLamps(_world.View, lamps);
        Assert.ContainsSingle(lamps);
    }

    [TestMethod]
    [DataRow("""{ "command": "walk", "who": "activator", "to": "right", "speed": 1, "when": "ready" }""", false)]
    [DataRow("""{ "command": "say", "text": "asked", "when": "activator.mood > 0" }""", true)]
    public void AStepWaitsOnlyIfItsConditionHoldsOrReadsWhoeverIsAway(string step, bool waits)
    {
        Start($$"""
            { "id": "a", "whileAway": "waits", "roles": { "captain": {}, "activator": {} }, "steps": [{ "sets": [{ "fact": "activator.mood", "to": 1 }] }, { "release": "activator" }, { "wait": 0.5 },
              {{step}}, { "command": "say", "text": "then" }] }
            """);
        Play("a", _hero);
        Run(2);
        _world.Leave(_hero);
        Run(20);
        AssertTold(waits ? [] : ["then", "a Finished"]);
        _world.Return(_hero);
        Run(20);
        AssertTold(waits ? ["asked", "then", "a Finished"] : []);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ASceneThatWaitsIsBrokenOffIfSomebodyDiesOrItIsStopped(bool isStopped)
    {
        Start("""
            { "id": "a", "whileAway": "waits", "roles": { "captain": {}, "guard": {} }, "steps": [{ "wait": 5 }], "afterwards": [{ "command": "say", "text": "after", "after": "brokenOff" }] }
            """);
        Play("a", default);
        Run(3);
        _world.Leave(Find("guard"));
        Run(20);
        AssertTold();
        if (isStopped)
        {
            _world.Request(_scenes.Stop, new StopScene(_world.Entity, new("a")));
        }
        else
        {
            _world.Request(_life.Kill, new Kill(Find("captain")));
        }
        RunUntil(() => _told.Count == 2);

        AssertTold("after", "a BrokenOff");
        Assert.AreEqual(1, _scenes.CountOf(_world.View, new("a")));
        Assert.IsFalse(LevelScenes.IsOn(_world.View, new("a")));
    }

    [TestMethod]
    public void SignalThatCameEarlierCountsOnceForEachLine()
    {
        Start("""
            { "id": "a", "steps": [
              { "wait": 0.5 }, { "signal": "lever" }, { "command": "say", "text": "one" },
              { "all": [{ "steps": [{ "signal": "lever" }, { "command": "say", "text": "x" }] }, { "steps": [{ "signal": "lever" }, { "command": "say", "text": "y" }] }] }
            ] }
            """);
        Play("a");
        Run(2);
        Pull();
        Run(8);
        AssertTold("one");
        Pull();
        Run(1);
        AssertTold("x", "y", "a Finished");
    }
}
