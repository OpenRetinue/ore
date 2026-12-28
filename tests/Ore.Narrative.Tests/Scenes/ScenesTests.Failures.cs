// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.Scenes;

/// <content>Steps that fail, are refused or take too long.</content>
public sealed partial class ScenesTests
{
    [TestMethod]
    public void WhoeverFindsNoWayIsPutThereIfTheStepSaysSo()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [
              { "command": "walk", "who": "captain", "to": "left", "speed": 1, "within": 0.5, "ifFails": "put" }, { "command": "count_walks" }, { "wait": 0.3 },
              { "command": "walk", "who": "captain", "to": [-5, 0, 25], "speed": 1, "ifFails": "put" },
              { "command": "walk", "who": "guard", "to": [500, 0, 0], "speed": 1, "ifFails": "put" }, { "command": "say", "text": "on" }] }
            """);
        Play("a");
        Run(6);
        Assert.AreEqual(-9.5f, X("captain"), 0.1f);
        Run(6);
        AssertTold("0 walks", "on", "a Finished");
        Assert.AreEqual(25, _world.View.GetPlace(Find("captain")).Position.Z, 0.1f);
        Assert.AreEqual(10, X("guard"), 0.1f);
        Assert.HasCount(4, _warnings);
        Assert.Contains("it took too long", _warnings[0]);
        Assert.Contains("no way leads there", _warnings[1]);
        Assert.Contains("no way leads there", _warnings[2]);
        Assert.Contains("finds no room", _warnings[3]);
    }

    [TestMethod]
    public void WhoeverIsStoppedByOthersHasArrivedIfNearEnoughAndElseTriesAgain()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [
              { "command": "walk", "who": "captain", "to": [10, 0, 0], "speed": 10, "nearEnough": 1 }, { "command": "say", "text": "near" },
              { "command": "walk", "who": "captain", "to": [10, 0, 0], "speed": 10, "retryAfter": 1, "retries": 2, "ifFails": "put" }] }
            """);
        Play("a");
        RunUntil(() => _told.Count > 0);
        Run(6 * TicksPerSecond);
        AssertTold("near");
        Assert.IsInRange(9, 9.5f, X("captain"));

        _world.PutBodies([new BodyPlacement(Find("guard"), new NavigationPlace(new Vector3(20, 0, 0)), 0)]);
        RunUntil(() => _told.Count > 0);
        AssertTold("a Finished");
        Assert.AreEqual(10, X("captain"), 0.1f);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WalkThatTakesTooLongStopsAndEndsTheSceneIfItSaysSo()
    {
        Start("""
            { "id": "a", "roles": { "captain": {} }, "steps": [
              { "command": "walk", "who": "captain", "to": "left", "speed": 1, "within": 0.5 }, { "wait": 1 },
              { "command": "walk", "who": "captain", "to": "left", "speed": 1, "within": 0.5, "ifFails": "end" }, { "command": "say", "text": "never" }] }
            """);
        Play("a");
        Run(8);
        float stopped = X("captain");
        Run(5);
        Assert.AreEqual(stopped, X("captain"));
        Run(20);
        AssertTold("a BrokenOff");
    }

    [TestMethod]
    [DataRow(true, 1, new string[0])]
    [DataRow(false, 0, new[] { "a BrokenOff" })]
    public void RefusedStepTriesAgainAfterItsSecondsAndThenEndsTheSceneIfItSaysSo(bool opens, int rings, string[] told)
    {
        Start("""
            { "id": "a", "steps": [
              { "command": "ring", "bell": "lever", "retryAfter": 1, "retries": 2, "ifFails": "end" }, { "command": "say", "text": "rung" }] }
            """);
        _ringIsShut = true;
        Play("a");
        Run(1);
        _ringIsShut = !opens;
        Run(40);

        List<EntityId> found = [];
        _world.View.FindRules<Ring>(found);
        Assert.HasCount(rings, found);
        AssertTold(told);
    }

    [TestMethod]
    public void TheLimitOfAStepDoesNotRunWhileItWaitsForItsNextTry()
    {
        Start("""{ "id": "a", "steps": [{ "command": "ring", "bell": "lever", "within": 0.5, "retryAfter": 1, "retries": 1 }] }""");
        _ringIsShut = true;
        Play("a");
        Run(2);
        _ringIsShut = false;
        Run(10);

        List<EntityId> found = [];
        _world.View.FindRules<Ring>(found);
        Assert.ContainsSingle(found);
    }

    [TestMethod]
    public void CommandThatDoesNotWaitIsNotDoneWhileItTriesAgain()
    {
        Start("""
            { "id": "a", "steps": [{ "command": "play", "scene": "b", "retryAfter": 1, "retries": 3 }, { "command": "say", "text": "begun" }] },
            { "id": "b", "steps": [{ "wait": 1.5 }] }
            """);
        Play("b");
        Play("a");
        Run(40);
        AssertTold("b Finished", "begun", "a Finished", "b Finished");
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WhatLosesHasStoppedBeforeTheNextStep()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [
              { "first": [
                { "wait": 0.3 },
                { "command": "walk", "who": "captain", "to": "left", "speed": 1 },
                { "all": [{ "command": "walk", "who": "guard", "to": "right", "speed": 1 }, { "wait": 9 }] }
              ] },
              { "command": "count_walks" }] }
            """);
        Play("a");
        Run(2);
        Assert.AreEqual(2, CountWalks(_world.View));
        Run(4);
        AssertTold("0 walks", "a Finished");
    }

    [TestMethod]
    public void WhoeverLosesDoesNothingMore()
    {
        Start("""
            { "id": "a", "steps": [{ "first": [
                { "signal": "lever" },
                { "steps": [{ "signal": "lever" }, { "command": "say", "text": "loser" }] }
              ] }], "afterwards": [{ "command": "say", "text": "after" }] },
            { "id": "b", "steps": [{ "first": [{ "command": "say", "text": "winner" }, { "command": "say", "text": "loser" }] }] }
            """);
        Play("a");
        Run(2);
        Pull();
        Run(1);
        AssertTold("after", "a Finished");

        Play("b");
        Run(5);
        AssertTold("winner", "b Finished");
    }

    [TestMethod]
    public void NoStepFollowsOnceSomebodyIsLost()
    {
        Start("""{ "id": "a", "roles": { "captain": {} }, "steps": [{ "command": "walk", "who": "captain", "to": "left", "speed": 1 }, { "command": "say", "text": "too late" }] }""");
        Play("a");
        Run(2);
        _world.Request(_life.Kill, new Kill(Find("captain")));
        Run(3);
        AssertTold("a BrokenOff");
    }

    [TestMethod]
    public void ASceneWhoseLineThrowsIsBrokenOff()
    {
        Start("""{ "id": "a", "roles": { "captain": {}, "guard": { "held": false } }, "steps": [{ "wait": 0.2 }, { "hold": "guard", "within": 0.2 }, { "command": "say", "text": "on" }] }""");
        Play("a");
        Run(1);
        _busy.Add("guard");
        _logThrows = true;
        Assert.AreEqual(1, StepWithErrors(10));
        AssertTold("a BrokenOff");
    }

    private int StepWithErrors(int steps)
    {
        int errors = 0;
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
            errors += _world.Errors.Count;
        }
        return errors;
    }

    // The lever has neither a body nor a volume.
    [TestMethod]
    public void CommandThatThrowsIsAFailedStep()
    {
        Start("""{ "id": "a", "roles": { "captain": {} }, "steps": [{ "command": "walk", "who": "captain", "to": "lever", "speed": 1 }, { "wait": 0.1 }] }""");
        Play("a");
        _world.Step();
        Assert.Contains("'lever' has neither a body nor a volume", Assert.ContainsSingle(_world.Errors).Exception.Message);
        Run(3);
        AssertTold("a Finished");
    }

    [TestMethod]
    public void OneThatCountsOnlyIfItWasNotBrokenOffCanHappenAgain()
    {
        Start("""{ "id": "a", "times": 1, "countsIfBrokenOff": false, "steps": [{ "wait": 0.3 }], "afterwards": [{ "command": "say", "text": "seen", "when": "has_played(a)" }] }""");
        Play("a");
        Run(2);
        Assert.IsNotNull(_world.Check(_scenes.Skip, new SkipScene(_world.Entity, new("a"))));
        _world.Request(_scenes.Stop, new StopScene(_world.Entity, new("a")));
        Run(1);
        AssertTold("a BrokenOff");
        Play("a");
        Run(5);
        AssertTold("seen", "a Finished");

        byte[] save = Save();
        Assert.IsEmpty(Declare("""{ "id": "other", "steps": [{ "wait": 1 }] }"""));
        Take(Load(save));
        Run(1);
        save = Save();
        Assert.IsEmpty(Declare("""{ "id": "a", "times": 1, "steps": [{ "wait": 0.3 }] }"""));
        Take(Load(save));
        Assert.Contains("already", _world.Check(new Attach(_world.Entity, new PlayScene(new("a"))))!.Reason);
    }
}
