// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Presentation.Bodies;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.Scenes;

/// <content>At what the people of a scene look, and to what they reach.</content>
public sealed partial class ScenesTests
{
    [TestMethod]
    [DataRow("""{ "gaze": { "who": "cook", "at": "captain" } }""", "'cook' is not one of the roles that the scene holds")]
    [DataRow("""{ "gaze": { "who": "activator", "at": "captain" } }""", "'activator' is not one of the roles that the scene holds")]
    [DataRow("""{ "gaze": { "who": [], "at": "captain" } }""", "'who' names somebody")]
    [DataRow("""{ "gaze": { "who": "captain", "at": "lef" } }""", "'lef' is not one of the roles or a thing")]
    [DataRow("""{ "gaze": { "who": "captain", "at": { "between": ["captain", { "of": "lef", "bone": "hand-r" }] } } }""", "'lef' is not one of the roles or a thing")]
    [DataRow("""{ "gaze": { "who": "captain", "at": { "of": "guard", "when": "hit" } } }""", "'when' is for the entries of a timeline")]
    [DataRow("""{ "gaze": { "who": "captain", "at": "captain", "chest": 1.5 } }""", "'chest' is from 0 to 1")]
    [DataRow("""{ "gaze": { "who": "captain", "chest": 0.5 } }""", "goes with 'at'")]
    [DataRow("""{ "reachFor": { "who": "cook", "at": "captain" } }""", "'cook' is not one of the roles that the scene holds")]
    [DataRow("""{ "reachFor": { "who": "captain", "turnsPalm": true } }""", "go with 'at'")]
    [DataRow("""{ "reachFor": { "who": "captain", "at": "captain", "distance": -1 } }""", "'distance' is 0 or more")]
    public void WhatIsWrongInAGazeOrAReachIsToldAtLoad(string step, string expected)
    {
        IReadOnlyList<ContentProblem> problems = Declare($$"""{ "id": "a", "roles": { "captain": {}, "activator": { "held": false } }, "steps": [{{step}}] }""");

        Assert.Contains(problem => problem.Message.Contains(expected, StringComparison.Ordinal), problems, string.Join('\n', problems));
    }

    [TestMethod]
    [DoNotParallelize]
    public void AGazeLastsUntilTheNextOfThePersonTheEndOfItsTimeOrTheEndOfTheScene()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {}, "activator": {} }, "takesCamera": "activator", "steps": [{ "cameraReturns": { "seconds": 0 } }, { "timeline": { "seconds": 5, "entries": [
              { "time": 0, "gaze": { "who": ["captain", "guard"], "at": "activator" } },
              { "time": 1, "gaze": { "who": "guard" } },
              { "time": 2, "gaze": { "who": "captain", "at": { "of": "guard", "bone": "hand-r" }, "chest": 0.6, "seconds": 0.5 } },
              { "time": 3, "gaze": { "who": ["guard", "captain"], "at": [1, 2, 3] } }] } }] }
            """);
        SceneGaze gaze = new(_scenes);
        (EntityId captain, EntityId guard) = (Find("captain"), Find("guard"));
        Play("a");
        Run(5);
        Assert.AreEqual((new GazeTarget(new BodyTarget(_hero)), new GazeTarget(new BodyTarget(_hero))), (gaze.Find(_world.View, captain), gaze.Find(_world.View, guard)));
        Assert.IsNull(gaze.Find(_world.View, _hero));
        WorldView world = _world.View;
        Assert.AreEqual(0, Allocations.WhenWarm(() => gaze.Find(world, captain)));
        Run(10);
        Assert.AreEqual((new GazeTarget(new BodyTarget(_hero)), null), (gaze.Find(_world.View, captain), gaze.Find(_world.View, guard)));
        Run(8);
        Assert.AreEqual((new GazeTarget(new BodyTarget(guard, "hand-r")) { Chest = 0.6f }, null), (gaze.Find(_world.View, captain), gaze.Find(_world.View, guard)));
        Take(Load(Save()));
        Assert.AreEqual((new GazeTarget(new BodyTarget(guard, "hand-r")) { Chest = 0.6f }, null), (gaze.Find(_world.View, captain), gaze.Find(_world.View, guard)));
        Run(5);
        Assert.IsNull(gaze.Find(_world.View, captain));
        Run(7);
        Assert.AreEqual((new GazeTarget(new BodyTarget(new Vector3(1, 2, 3))), new GazeTarget(new BodyTarget(new Vector3(1, 2, 3)))), (gaze.Find(_world.View, captain), gaze.Find(_world.View, guard)));
        Run(20);
        AssertTold("camera back in 0 s", "a Finished");
        Assert.IsNull(gaze.Find(_world.View, captain));
    }

    [TestMethod]
    [DoNotParallelize]
    public void AGazeBetweenTwoGoesAlongWithBothAndIsOverWithoutOne()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": {} }, "steps": [
              { "gaze": { "who": "captain", "at": { "between": ["guard", { "of": "activator", "bone": "hand-r" }], "share": 0.25 } } },
              { "reachFor": { "who": "captain", "at": { "between": ["activator", [1, 2, 3]] } } }, { "wait": 5 }] }
            """);
        SceneGaze gaze = new(_scenes);
        (EntityId captain, EntityId guard) = (Find("captain"), Find("guard"));
        ReachTarget reach = new(new BodyTarget(_hero)) { Second = new(new BodyTarget(new Vector3(1, 2, 3)), 0.5f) };
        Play("a");
        Run(4);
        Assert.AreEqual(new GazeTarget(new BodyTarget(guard)) { Second = new(new BodyTarget(_hero, "hand-r"), 0.25f) }, gaze.Find(_world.View, captain));
        Assert.AreEqual(reach, new SceneReach(_scenes).Find(_world.View, captain, BodySide.Right));
        WorldView world = _world.View;
        Assert.AreEqual(0, Allocations.WhenWarm(() => gaze.Find(world, captain)));

        _world.Remove(guard);
        Run(2);
        Assert.IsNull(gaze.Find(_world.View, captain));
        Assert.AreEqual(reach, new SceneReach(_scenes).Find(_world.View, captain, BodySide.Right));
    }

    [TestMethod]
    public void NobodyLooksAtADeadActivatorAnyMoreOnceTheyAreRemoved()
    {
        Start("""{ "id": "a", "roles": { "captain": {}, "activator": { "optional": true } }, "steps": [{ "gaze": { "who": "captain", "at": "activator" } }, { "wait": 5 }] }""");
        SceneGaze gaze = new(_scenes);
        _world.Request(_life.Kill, new Kill(_hero));
        Run(1);
        Play("a");
        Run(4);
        Assert.AreEqual(new GazeTarget(new BodyTarget(_hero)), gaze.Find(_world.View, Find("captain")));

        _world.Remove(_hero);
        Run(2);
        Assert.IsNull(gaze.Find(_world.View, Find("captain")));
        AssertTold();
    }

    [TestMethod]
    public void OnlyWhomTheSceneHoldsLooksWhereItSays()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {} }, "steps": [{ "gaze": { "who": "captain", "at": { "before": "guard", "meters": 2 } } }, { "wait": 0.5 }, { "release": "captain" }, { "wait": 0.5 }, { "hold": "captain" }, { "wait": 1 }] }
            """);
        SceneGaze gaze = new(_scenes);
        Play("a");
        Run(4);
        GazeTarget? before = gaze.Find(_world.View, Find("captain"));
        Assert.IsNotNull(before?.At.Point);
        Run(5);
        Assert.IsNull(gaze.Find(_world.View, Find("captain")));
        Run(7);
        Assert.AreEqual(before, gaze.Find(_world.View, Find("captain")));
    }

    [TestMethod]
    [DoNotParallelize]
    public void EachHandReachesUntilItsOwnNextReachAndLetsGoWithoutAPlace()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "guard": {}, "arrow": { "what": "dart", "on": "guard" } }, "steps": [{ "timeline": { "seconds": 5, "entries": [
              { "time": 0, "reachFor": { "who": "captain", "hand": "both", "at": "arrow", "distance": 0.2, "turnsPalm": true } },
              { "time": 1, "reachFor": { "who": "captain", "at": { "of": "guard", "bone": "hand-r" } } },
              { "time": 2, "gaze": { "who": "captain", "at": "guard" } },
              { "time": 3, "reachFor": { "who": "captain", "hand": "right" } },
              { "time": 4, "reachFor": { "who": "captain" } }] } }] }
            """);
        SceneReach reach = new(_scenes);
        EntityId captain = Find("captain");
        Play("a");
        Run(5);
        ReachTarget both = new(new BodyTarget(Find("arrow"))) { Distance = 0.2f, TurnsPalm = true };
        Assert.AreEqual((both, both), Hands());
        WorldView world = _world.View;
        Assert.AreEqual(0, Allocations.WhenWarm(() => reach.Find(world, captain, BodySide.Left)));
        Run(20);
        Assert.AreEqual((both, new ReachTarget(new BodyTarget(Find("guard"), "hand-r"))), Hands());
        Run(10);
        Assert.AreEqual((both, null), Hands());
        Run(10);
        Assert.AreEqual((null, null), Hands());

        (ReachTarget?, ReachTarget?) Hands() => (reach.Find(_world.View, captain, BodySide.Left), reach.Find(_world.View, captain, BodySide.Right));
    }
}
