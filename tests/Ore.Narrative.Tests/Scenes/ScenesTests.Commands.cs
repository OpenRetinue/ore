// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Things;

namespace Ore.Narrative.Tests.Scenes;

/// <content>What the commands of a scene do.</content>
public sealed partial class ScenesTests
{
    [TestMethod]
    public void WalkTakesTheSpeedOfThePersonAndAJumpEndsWithItsLandingAlsoWhenItIsCutOff()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "takesControl": "captain", "steps": [
              { "command": "walk", "who": "captain", "to": "left" },
              { "command": "jump", "who": "captain", "to": "right", "seconds": 1, "height": 2 },
              { "command": "say", "text": "landed" },
              { "command": "jump", "who": "captain", "to": "left", "seconds": 1, "height": 2 }] }
            """);
        Play("a");
        RunUntil(() => _world.View.TryGetJump(Find("captain"), out _));
        Assert.AreEqual(-5, X("captain"), 1.1f);
        Assert.IsEmpty(_told);
        RunUntil(() => _told.Count > 0);
        AssertTold("landed");
        Assert.AreEqual(5, X("captain"), 0.1f);

        Run(TicksPerSecond / 2);
        _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a")));
        Run(1);
        AssertTold("a Skipped");
        Assert.IsTrue(_world.View.TryGetJump(Find("captain"), out _));
        Run(TicksPerSecond);
        Assert.AreEqual(-5, X("captain"), 0.1f);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WhoeverWalksCanFaceSomebodyMeanwhile()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [
              { "command": "put", "who": "guard", "at": "left" }, { "command": "put", "who": "captain", "at": [0, 0, 0] },
              { "command": "walk", "who": "captain", "to": "right", "seconds": 2, "faces": "guard" }] }
            """);
        Play("a");
        Run(TicksPerSecond);
        Assert.IsGreaterThan(1, X("captain"));
        Assert.AreEqual(-MathF.PI / 2, _world.View.GetFacing(Find("captain")), 0.01f);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WalkTakesItsSecondsAndTheLogTellsWhoHasToHurry()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [
              { "command": "put", "who": "captain", "at": "left" },
              { "command": "walk", "who": "captain", "to": "right", "seconds": 2 }, { "command": "walk", "who": "captain", "to": "left", "seconds": 0.5 }, { "command": "say", "text": "there" }] }
            """);
        Play("a");
        Run(TicksPerSecond + 1);
        Assert.AreEqual(0, X("captain"), 0.6f);
        Run(TicksPerSecond);
        Assert.AreEqual(5, X("captain"), 0.1f);
        Assert.IsEmpty(_warnings);
        Run(TicksPerSecond);
        AssertTold("there", "a Finished");
        Assert.Contains("20.0 metres per second to be there in time, and usually walks 10.0", Assert.ContainsSingle(_warnings));
    }

    [TestMethod]
    public void APlaceIsFoundBeforeSomebodyOrBetweenTwoWhenTheCommandIsGiven()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [
              { "command": "put", "who": "captain", "at": { "between": ["left", "right"], "share": 0.8 } },
              { "command": "face", "who": "captain", "at": "right" },
              { "command": "walk", "who": "guard", "to": { "before": "captain", "meters": -2 } }] }
            """);
        Play("a");
        RunUntil(() => _told.Count > 0);
        Assert.AreEqual(3, X("captain"), 0.05f);
        Assert.AreEqual(1, X("guard"), 0.1f);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void ASceneThrowsSomebodyAwayFromAPlace()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [
              { "command": "put", "who": "captain", "at": [2, 0, 0] }, { "command": "push", "who": "captain", "from": [0, 0, 0], "metres": 3 }, { "wait": 1 }] }
            """);
        Play("a");
        RunUntil(() => _told.Count > 0);
        Assert.AreEqual(5, X("captain"), 0.1f);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WhatASceneHidesIsShownAgainWhenItEndsUnlessItIsHiddenAfterwards()
    {
        Start("""
            { "id": "a", "takesControl": "captain", "roles": { "captain": {}, "guard": {} }, "steps": [
              { "all": [{ "command": "hide", "who": "captain" }, { "command": "hide", "who": "guard" }, { "command": "hide", "who": "lever" }] },
              { "wait": 1 }, { "command": "show", "who": "lever" }, { "release": "guard" }, { "wait": 1 }],
              "afterwards": [{ "command": "hide", "who": "lever", "after": "skipped" }] }
            """);
        Play("a");
        Run(TicksPerSecond / 2);
        AssertHidden("captain", "guard", "lever");
        Run(TicksPerSecond);
        AssertHidden("captain");
        Run(TicksPerSecond);
        AssertTold("a Finished");
        AssertHidden();

        Play("a");
        Run(TicksPerSecond / 2);
        _world.Request(_scenes.Skip, new SkipScene(_world.Entity, new("a")));
        Run(1);
        AssertTold("a Skipped");
        AssertHidden("lever");

        void AssertHidden(params string[] expected) =>
            Assert.AreSequenceEqual(expected, CanBeHidden.Where(name => _world.View.IsHidden(Find(name))));
    }

    [TestMethod]
    public void WhoeverIsHiddenInNobodysWayStandsWhereAnotherArrivesAndBothWalkAwayAfterwards()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [
              { "command": "hide", "who": ["guard", "lever", "left"], "inTheWay": false },
              { "command": "walk", "who": "captain", "to": [10, 0, 0], "speed": 20 }, { "command": "show", "who": ["right", "lever"] }, { "wait": 0.5 }] }
            """);
        _world.Remove(Find("left"));
        Play("a");
        Run(3);
        Assert.IsTrue(_world.View.IsHidden(Find("guard")));
        Assert.IsTrue(_world.View.IsHidden(Find("lever")));
        RunUntil(() => !_world.View.IsHidden(Find("lever")));
        Assert.AreEqual((10, 10), (X("captain"), X("guard")));
        Assert.IsTrue(_world.View.IsHidden(Find("guard")));
        RunUntil(() => _told.Count > 0);
        AssertTold("a Finished");
        Assert.IsFalse(_world.View.IsHidden(Find("guard")));
        Assert.Contains("'left' is not there", Assert.ContainsSingle(_warnings));

        _world.Attach(Find("guard"), new MoveTo(new Walk(new NavigationPlace(new Vector3(15, 0, 0)), 10)));
        _world.Attach(Find("captain"), new MoveTo(new Walk(new NavigationPlace(new Vector3(5, 0, 0)), 10)));
        Run(TicksPerSecond);
        Assert.AreEqual((5, 15), (X("captain"), X("guard")));
    }

    [TestMethod]
    public void ClipLastsItsSecondsEachTimeAndOneThatLoopsUntilItsMoment()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [
              { "command": "animate", "who": "captain", "clip": "wave", "seconds": 1, "times": 2 }, { "command": "say", "text": "waved" },
              { "all": [{ "command": "animate", "who": "captain", "clip": "sway", "seconds": 1, "loops": true, "untilMoment": "x" }, { "steps": [{ "wait": 3 }, { "moment": "x" }] }] }] }
            """);
        Play("a");
        Run(16);
        AssertClip("wave", 0.5f);
        Assert.IsEmpty(_told);
        Run(8);
        AssertTold("waved");
        Run(12);
        AssertClip("sway", 0.4f);
        RunUntil(() => _told.Count > 0);
        AssertTold("a Finished");
        Assert.IsFalse(_world.View.TryGetClip(Find("captain"), out _));
        Assert.IsEmpty(_warnings);
        _world.Attach(Find("captain"), new Animate("nod", 0.7f) { Times = 2.5f });
        Run(1);
        Assert.IsTrue(_world.View.TryGetClip(Find("captain"), out CurrentClip nod) && nod.Elapsed is >= 0 and < 0.11f, $"{nod.Elapsed}");

        void AssertClip(string name, float elapsed)
        {
            Assert.IsTrue(_world.View.TryGetClip(Find("captain"), out CurrentClip clip));
            Assert.AreEqual((name, 1f), (clip.Name, clip.Seconds));
            Assert.AreEqual(elapsed, clip.Elapsed, 0.21f);
        }
    }

    [TestMethod]
    public void ClipLastsAsLongAsAFormulaSays()
    {
        Start("""{ "id": "a", "roles": { "activator": {} }, "steps": [{ "command": "animate", "who": "activator", "clip": "wave", "seconds": "activator.mood * 2" }] }""");
        _world.SetFact(new SetFact(_names["mood"], 1.5f, _hero));
        Play("a");
        Run(2);

        Assert.IsTrue(_world.View.TryGetClip(_hero, out CurrentClip clip));
        Assert.AreEqual(3, clip.Seconds);
    }

    [TestMethod]
    [DataRow("\"times\": 1.8")]
    [DataRow("\"times\": 1.8, \"keepsPose\": true")]
    [DataRow("\"loops\": true, \"within\": 1.3, \"ifFails\": \"goOn\"")]
    public void AClipBeginsAtItsSecondAndPlaysAtItsSpeed(string how)
    {
        Start($$"""
            { "id": "a", "roles": { "captain": {} }, "steps": [
              { "command": "animate", "who": "captain", "clip": "wave", "seconds": 2, "startAt": 1, "speed": 2, {{how}} }] }
            """);
        Play("a");
        Run(1);
        AssertElapsed(0.5f);
        Run(6);
        AssertElapsed(0.1f);
        Run(5);
        Assert.IsEmpty(_told);
        Run(4);
        AssertTold("a Finished");

        void AssertElapsed(float elapsed)
        {
            Assert.IsTrue(_world.View.TryGetClip(Find("captain"), out CurrentClip clip));
            Assert.AreEqual((1f, 2f), (clip.Seconds, clip.Speed));
            Assert.AreEqual(elapsed, clip.Elapsed, 0.01f);
        }
    }

    [TestMethod]
    public void AClipWithATimeWarpIsAtItsHitInTimeAndEndsWithTheCurve()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [{ "timeline": { "seconds": 4, "entries": [
              { "effectTime": 2, "moment": "thrown", "command": "animate", "who": "captain", "clip": "throw", "seconds": 1.5, "hitAt": 0.6,
                "timeWarp": [[0, 0], [0.7, 0.12], [1.2, 0.6], [1.8, 0.85]], "blendInSeconds": 0.4, "keepsPose": true }] } }] }
            """);
        Play("a");
        CurrentClip clip = default;
        RunUntil(() => _world.View.TryGetClip(Find("captain"), out clip));
        Assert.AreEqual((0.4f, 1.5f), (clip.BlendInSeconds, clip.Seconds));
        RunUntil(() => _world.View.TryGetClip(Find("captain"), out clip) && clip.Elapsed > 0.1f);
        Assert.AreEqual(0.12f, clip.Elapsed, 0.03f);
        for (int step = 0; step < 5; step++)
        {
            float next = clip.Elapsed + (clip.Rate / TicksPerSecond);
            Run(1);
            _world.View.TryGetClip(Find("captain"), out clip);
            Assert.AreEqual(next, clip.Elapsed, 1e-4f);
        }
        Assert.AreEqual(0.6f, clip.Elapsed, 0.1f);
        Run(8);
        Assert.IsTrue(_world.View.TryGetClip(Find("captain"), out clip) && clip is { IsOver: true, Elapsed: 0.85f }, $"{clip}");
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void AClipThatKeepsItsPoseIsDoneForTheSceneAndLastsUntilAnotherOrder()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [
              { "command": "animate", "who": "captain", "clip": "kneel", "seconds": 1, "times": 1.5, "keepsPose": true, "blendOutSeconds": 0.8 }, { "command": "say", "text": "knelt" }, { "wait": 0.5 }] }
            """);
        Play("a");
        RunUntil(() => _told.Count == 1);
        AssertTold("knelt");
        RunUntil(() => _told.Count == 1);
        AssertTold("a Finished");
        Run(TicksPerSecond);
        Assert.IsTrue(_world.View.TryGetClip(Find("captain"), out CurrentClip clip));
        Assert.AreEqual(new CurrentClip("kneel", 1, 0.5f) { IsOver = true, BlendOutSeconds = 0.8f }, clip);

        _world.Attach(Find("captain"), new MoveTo(new Walk(new NavigationPlace(new Vector3(5, 0, 0)), 10)));
        Run(1);

        Assert.IsFalse(_world.View.TryGetClip(Find("captain"), out _));
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void SceneGoesOnWithoutWhomItTakesOutOfTheWorldAndNobodyHasDied()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [
              { "command": "remove", "who": "captain" }, { "command": "remove", "who": "lever" }, { "wait": 0.5 }, { "command": "walk", "who": "guard", "to": "right" }] }
            """);
        _world.Events.Listen<Died>(_ => _told.Add("died"));
        Play("a");
        for (int step = 0; step < 2 * TicksPerSecond; step++)
        {
            _world.Step();
            _world.Events.Deliver();
        }

        AssertTold("a Finished");
        Assert.AreEqual((default, default), (Find("captain"), Find("lever")));
        Assert.IsEmpty(_world.Errors);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void SoundIsPlayedAtWhoeverMakesItAtAPointOrWithoutAPlace()
    {
        Start("""
            { "id": "a", "steps": [{ "command": "play_sound", "sound": "bell", "at": "guard" }, { "command": "play_sound", "sound": "gong", "at": [1, 2, 3] }, { "command": "play_sound", "sound": "horn", "volume": 0.5, "pitch": [2, 2] }] }
            """);
        Play("a");
        Run(2);

        AssertTold("bell of guard at 10 0", "gong at 1 3", "horn 0.5 2", "a Finished");
    }

    [TestMethod]
    public void AVolumeOrAPitchThatMakesNoSenseIsAProblem() =>
        WrongRecords.AssertEachIsAProblem("scenes/all.json", Declare,
        [
            new(""" "volume": -1 """, "of at least 0"),
            new(""" "volume": [1, 0.5] """, "[least, most]"),
            new(""" "pitch": 0 """, "above 0"),
        ],
        static members => $$""" "steps": [{ "command": "play_sound", "sound": "bell", {{members}} }] """);

    [TestMethod]
    public void CameraIsShakenFromWhereSomebodyIsFromAPointOrEverywhere()
    {
        Start("""
            { "id": "a", "steps": [{ "command": "shake_camera", "strength": 2, "seconds": 0.5, "at": "guard", "reach": 20 }, { "command": "shake_camera", "strength": 1, "seconds": 3, "at": [1, 2, 3] },
              { "command": "shake_camera", "strength": "1 + 2", "seconds": 1 },
              { "command": "shake_camera", "strength": 0, "seconds": 2, "at": [1, 2, 3], "reach": 20, "innerReach": 10, "measuredFrom": "focus", "move": [0, 0.2, 0], "axes": "world", "swells": 3 }] }
            """);
        Play("a");
        Run(2);

        AssertTold("shaken 2 0.5 s at 10 0 within 20", "shaken 1 3 s at 1 3", "shaken 3 1 s", "shaken 0 2 s at 1 3 within 20 in full to 10 of Focus by <0, 0.2, 0> of World 3 times", "a Finished");
    }

    [TestMethod]
    public void AShakeThatMakesNoSenseIsAProblem() =>
        WrongRecords.AssertEachIsAProblem("scenes/all.json", Declare,
        [
            new(""" "strength": 0 """, "It does nothing"),
            new(""" "strength": 0, "move": [0, 0, 0] """, "It does nothing"),
            new(""" "strength": 0, "move": [0, -1, 0] """, "three lengths"),
            new(""" "strength": 1, "axes": "world" """, "'axes' goes with 'move'"),
            new(""" "strength": 1, "at": "captain", "innerReach": 5 """, "go with 'reach'"),
            new(""" "strength": 1, "at": "captain", "reach": 5, "innerReach": 5 """, "'innerReach' is below 'reach'"),
            new(""" "strength": 1, "at": "captain", "reach": 5, "measuredFrom": "leader" """, "'camera' or 'focus'"),
            new(""" "strength": 1, "swells": 1.5 """, "'swells' is a whole number"),
        ],
        static members => $$""" "steps": [{ "command": "shake_camera", "seconds": 1, {{members}} }] """);

    [TestMethod]
    public void WhoeverIsTakenAwayWhileHiddenLeavesNoWarning()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [{ "command": "hide", "who": "captain" }, { "wait": 2 }] }
            """);
        Play("a");
        Run(3);
        _world.Attach(Find("captain"), new Remove());
        Run(3);

        Assert.AreEqual(default, Find("captain"));
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WhoeverLeavesTheActiveWorldDuringAStepLeavesNoWarning()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [
              { "all": [{ "command": "walk", "who": "guard", "to": "right" }, { "release": "guard" }] }, { "command": "walk", "who": "guard", "to": "left" }, { "command": "say", "text": "on" }] }
            """);
        Play("a");
        Run(3);
        _world.Leave(Find("guard"));
        RunUntil(() => _told.Count == 2);

        AssertTold("on", "a Finished");
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WhoeverIsTakenOutByAChanceStaysInTheSceneIfItIsNotDrawn()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [
              { "command": "remove", "who": "guard", "chance": 0 }, { "command": "remove", "who": "captain", "chance": 1 },
              { "command": "walk", "who": "guard", "to": "right", "speed": 20 }] }
            """);
        Play("a");
        Run(10);
        AssertTold("a Finished");
        Assert.AreEqual(5, X("guard"), 0.1f);
        Assert.AreEqual(default, Find("captain"));
        Assert.IsEmpty(_warnings);
    }
}
