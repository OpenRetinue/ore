// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Presentation.Cameras;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.Scenes;

/// <content>Where a scene has somebody look.</content>
public sealed partial class ScenesTests
{
    [TestMethod]
    [DoNotParallelize]
    public void ViewTellsWhoHasNoControlWhatToSkipAndWhereToLook()
    {
        Start("""
            { "id": "a", "roles": { "activator": {} }, "takesControl": "activator", "takesCamera": "activator",
              "steps": [{ "look": "right", "from": "left", "seconds": 1 }, { "wait": 1 }] }
            """);
        ScenesView view = new(_scenes, static (world, thing) => world.TryGetPlace(thing, out NavigationPlace place) ? place.Position : null);
        EntityId[] party = [_hero, _friend];
        Assert.IsFalse(view.HasNoControl(_world.View, party));
        Assert.IsFalse(view.CanSkip(_world, _hero));
        List<SceneShot> shots = [];
        view.FindShots(_world.View, _friend, shots);
        Assert.IsEmpty(shots);

        Play("a");
        Run(3);

        Assert.IsTrue(view.HasNoControl(_world.View, party));
        Assert.IsTrue(view.CanSkip(_world, _hero));
        List<EntityId> listed = [.. party];
        WorldView worldView = _world.View;
        Assert.AreEqual(0, Allocations.WhenWarm(() => view.HasNoControl(worldView, listed)));
        World world = _world;
        Assert.AreEqual(0, Allocations.WhenWarm(() => view.CanSkip(world, _hero)));
        Assert.AreEqual(0, Allocations.WhenWarm(() => view.FindShots(worldView, _friend, shots)));
        view.FindShots(_world.View, _friend, shots);
        ShotPoint shown = Assert.ContainsSingle(shots).Point;
        Assert.AreEqual((5f, -5f), (shown.At.X, shown.From!.Value.X));
        Assert.IsTrue(view.TrySkip(_world, _hero, out DefinitionId skipped));
        Assert.AreEqual("a", skipped.Value);
        Run(2);
        Assert.IsFalse(view.HasNoControl(_world.View, party));
        view.FindShots(_world.View, _friend, shots);
        Assert.IsEmpty(shots);
    }

    // Each step is saved and loaded, also those after the return.
    [TestMethod]
    [DataRow(true, true, false)]
    [DataRow(true, true, true)]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    public void SceneGivesControlAndCameraBackAndGoesOn(bool givesControl, bool givesCamera, bool dies)
    {
        string control = givesControl ? """{ "release": "activator" }, """ : "";
        string camera = givesCamera ? """{ "cameraReturns": { "seconds": 1 } }, """ : "";
        Start($$"""
            { "id": "a", "roles": { "captain": {}, "guard": {}, "activator": {} }, "takesControl": "activator", "takesCamera": "activator", "steps": [
              { "attach": { "rule": "safe" }, "to": "controlled" }, { "look": "captain", "seconds": 0.3 }, { "all": [{{control}}{{camera}}{ "wait": 0.1 }] },
              { "wait": 2 }, { "command": "face", "who": "captain", "at": "activator" }, { "command": "walk", "who": "captain", "to": [-15, 0, 0], "speed": 10 }] },
            { "id": "b", "roles": { "activator": {} }, "takesControl": "activator", "takesCamera": "activator", "steps": [{ "wait": 0.1 }] }
            """);
        ScenesView view = new(_scenes, static (world, thing) => world.TryGetPlace(thing, out NavigationPlace place) ? place.Position : null);
        List<SceneShot> shots = [];
        Play("a");
        Run(3);
        Assert.AreEqual(2, CountSafe());
        Assert.IsTrue(view.CanSkip(_world, _hero));
        Run(4);

        AssertTold(givesCamera ? ["camera back in 1 s"] : []);
        Assert.AreEqual(givesControl ? 0 : 2, CountSafe());
        Assert.AreEqual(!givesControl, view.HasNoControl(_world.View, [_hero, _friend]));
        Assert.AreEqual(!givesControl, view.CanSkip(_world, _hero));
        view.FindShots(_world.View, _hero, shots);
        Assert.AreEqual(givesCamera, shots.Count == 0);
        Assert.AreEqual(givesControl && givesCamera, _world.Check(new Attach(_world.Entity, new PlayScene(new("b")) { Activator = _hero })) is null);
        Attach walk = new(_hero, new MoveTo(new Walk(new NavigationPlace(new Vector3(6, 0, 3)), 10)));
        Assert.AreEqual(givesControl, _world.Check(walk) is null);
        if (givesControl)
        {
            _world.Attach(walk);
            Run(8);
            Assert.AreEqual(6, _world.View.GetPlace(_hero).Position.X, 0.1f);
        }
        if (dies)
        {
            _world.Request(_life.Kill, new Kill(_hero));
        }
        else if (givesControl && givesCamera)
        {
            Play("b");
            Run(4);
            AssertTold("b Finished");
        }
        AssertTold();
        RunUntil(() => _told.Count > 0);

        AssertTold("a Finished");
        Assert.AreEqual(-15, X("captain"), 0.1f);
        Assert.IsEmpty(_warnings);
    }

    [TestMethod]
    public void WhatIsGivenBackInABranchIsNotGivenBackAgainAndNothingMoreNeedsIt()
    {
        Start("""
            { "id": "a", "roles": { "activator": {} }, "takesControl": "activator", "takesCamera": "activator", "steps": [
              { "if": "ready", "then": [{ "all": [{ "cameraReturns": { "seconds": 0 } }, { "cameraReturns": { "seconds": 0 } }] }, { "release": "activator" }] },
              { "look": "left", "seconds": 5 }, { "attach": { "rule": "safe" }, "to": "controlled" },
              { "attach": { "rule": "safe" }, "to": "activator" }, { "release": "activator" }, { "cameraReturns": { "seconds": 0 } }, { "command": "count_safe" }, { "wait": 0.1 }] }
            """);
        _world.SetFact(new SetFact(_names["ready"], 1));
        Play("a");
        Run(4);

        AssertTold("camera back in 0 s", "1 safe", "a Finished");
        Assert.HasCount(2, _warnings);
        Assert.Contains("steps[1]: a step before has given the camera back", _warnings[0]);
        Assert.Contains("steps[2]: a step before has given the control back", _warnings[1]);
    }

    // After a load no shot was seen, and the view is that of the player at once.
    [TestMethod]
    [DataRow(1f, false)]
    [DataRow(0f, false)]
    [DataRow(1f, true)]
    public void ViewFliesBackAsTheStepSays(float seconds, bool isLoaded)
    {
        Start(string.Create(CultureInfo.InvariantCulture, $$"""
            { "id": "a", "roles": { "activator": {} }, "takesCamera": "activator", "cameraReturns": { "seconds": 5 }, "steps": [
              { "look": "door_view", "seconds": 0.3 }, { "cameraReturns": { "seconds": {{seconds}} } }] }
            """));
        ScenesView view = new(_scenes, static (_, _) => null);
        List<SceneShot> shots = [];
        ShotCamera camera = NewCamera();
        Play("a");
        ShotPose? pose = null;
        for (int steps = 0; steps < 2 || shots.Count > 0; steps++)
        {
            Assert.IsLessThan(10, steps);
            pose = Step();
        }
        Assert.AreEqual(seconds > 0, pose is not null);
        if (isLoaded)
        {
            _world = Load(Save());
            camera = NewCamera();
        }
        for (int steps = 2; steps < 10; steps++)
        {
            Assert.AreEqual(seconds > 0 && !isLoaded, Step() is not null);
        }
        Assert.IsNull(Step());

        ShotCamera NewCamera()
        {
            OrbitCameraSettings settings = new() { MinDistance = 2, MaxDistance = 20, MinTilt = 0.2f, MaxTilt = 1.2f };
            ShotCamera camera = new(new OrbitCamera(settings, 1, 0.8f, 10), settings);
            camera.Attach(_world);
            return camera;
        }

        ShotPose? Step()
        {
            _world.Step();
            _world.Events.Deliver();
            view.FindShots(_world.View, _hero, shots);
            return camera.Follow(shots, 70, 1f / TicksPerSecond);
        }
    }

    // Each step is saved and loaded, and the camera is a new one, so the place in the flight comes from the save alone.
    [TestMethod]
    [DataRow("linear", 0.25f)]
    [DataRow("in", 0.0625f)]
    [DataRow("out", 0.4375f)]
    [DataRow("inOut", 0.1464f)]
    public void CutIsThereAtOnceAndAFlightIsAsFarAsItsTimeSays(string easing, float share)
    {
        Start($$"""
            { "id": "a", "roles": { "activator": {} }, "takesCamera": "activator", "steps": [
              { "look": "door_view", "seconds": 0 }, { "look": "table_view", "flight": { "seconds": 2, "easing": "{{easing}}" } }] }
            """);
        Play("a");
        ShotPose pose = RunTo(1, 0.5f, out List<SceneShot> shots);
        Assert.AreEqual(shots[0].Since, shots[1].Since, "The flight begins in the step of the cut.");

        Assert.AreEqual(10 * share, pose.Position.X, 1e-3f);
        Assert.AreEqual(60 - (20 * share), pose.FieldOfView, 1e-3f);
        Vector3 seen = Vector3.Transform(-Vector3.UnitZ, pose.Orientation);
        Assert.AreEqual(share * MathF.PI / 2, MathF.Atan2(seen.X, seen.Z), 1e-3f);
    }

    [TestMethod]
    public void AFlightBeginsWhereTheOneBeforeIsAndLeansAsItsShotDoes()
    {
        Start("""
            { "id": "a", "roles": { "activator": {} }, "takesCamera": "activator", "steps": [
              { "look": "door_view", "seconds": 0 }, { "look": "table_view", "flight": { "seconds": 2 } },
              { "look": "door_view", "flight": { "seconds": 1 }, "seconds": 0.5 }, { "look": "table_view", "flight": { "seconds": 1 } },
              { "look": "tilted_view", "flight": { "seconds": 1 } }] }
            """);
        Play("a");
        // The third flight begins while the second is halfway.
        Assert.AreEqual(7.5f, RunTo(3, 0.5f, out List<SceneShot> shots).Position.X, 1e-3f);
        Assert.HasCount(3, shots, "The cut is long over.");
        // The right hand of a camera that leans to the right is lower.
        Assert.AreEqual(-MathF.Sin(MathF.PI / 36), Vector3.Transform(Vector3.UnitX, RunTo(4, 0.5f, out shots).Orientation).Y, 1e-3f);
        Run(6);
        AssertTold("a Finished");
    }

    [TestMethod]
    public void AFlightIsAtAPointAfterItsShareOfTheTime()
    {
        Start("""
            { "id": "a", "roles": { "activator": {} }, "takesCamera": "activator", "steps": [
              { "look": "door_view", "seconds": 0 },
              { "look": "door_view", "flight": { "seconds": 2, "through": [{ "shot": "table_view", "at": 0.25 }, { "from": [2, 0, 0], "look": [2, 0, 5], "at": 0.75 }] } }] }
            """);
        Play("a");
        Assert.AreEqual(10, RunTo(1, 0.5f, out _).Position.X, 1e-3f);
        Assert.AreEqual(2, RunTo(1, 1.5f, out _).Position.X, 1e-3f);
    }

    // The captain walks away, turns round and comes back. Each step of the world is drawn in six frames.
    [TestMethod]
    [DoNotParallelize]
    public void ACameraThatGoesAlongKeepsItsMetersAndNeverJerks()
    {
        const int Frames = 6;
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": {} }, "takesCamera": "activator", "steps": [
              { "look": { "of": "captain", "forward": 2, "up": 1 }, "from": { "of": "captain", "forward": -3, "right": 1 }, "seconds": 0 },
              { "wait": 0.5 },
              { "command": "walk", "who": "captain", "to": [2, 0, 0], "speed": 2 }, { "command": "walk", "who": "captain", "to": [-10, 0, 0], "speed": 2 }] }
            """);
        ScenesView view = new(_scenes, static (world, thing) => world.TryGetPlace(thing, out NavigationPlace place) ? place.Position : null);
        List<SceneShot> shots = [];
        List<Vector3> ways = [];
        Play("a");
        RunUntil(() => { view.FindShots(_world.View, _hero, shots); return shots.Count > 0; });
        AssertAt(1e-3f);
        for (int step = 0; step < 120; step++)
        {
            _world.Step();
            for (int frame = 1; frame <= Frames; frame++)
            {
                view.FindShots(_world.View, _hero, shots, frame / (float)Frames);
                ways.Add(shots[^1].Point.From!.Value);
            }
            if (step is 60 or 119)
            {
                AssertAt(0.02f);
            }
        }
        List<Vector3> speeds = [.. ways.Zip(ways.Skip(1), static (one, two) => (two - one) * Frames * TicksPerSecond)];
        Assert.IsGreaterThan(3, speeds.Max(static speed => speed.Length()), "It goes round behind the captain.");
        Assert.IsLessThan(1, speeds.Zip(speeds.Skip(1), static (one, two) => Vector3.Distance(one, two)).Max());

        WorldView world = _world.View;
        Assert.AreEqual(0, Allocations.WhenWarm(() => view.FindShots(world, _hero, shots)));
        _world = Load(Save());
        view.FindShots(_world.View, _hero, shots);
        AssertAt(1e-3f);

        void AssertAt(float most)
        {
            EntityId captain = Find("captain");
            Vector3 at = _world.View.GetPlace(captain).Position;
            (float x, float z) = MathF.SinCos(_world.View.GetFacing(captain));
            Assert.IsLessThan(most, Vector3.Distance(at + new Vector3((-3 * x) - z, 0, (-3 * z) + x), shots[^1].Point.From!.Value), $"tick {_world.Tick}");
            Assert.IsLessThan(most, Vector3.Distance(at + new Vector3(2 * x, 1, 2 * z), shots[^1].Point.At), $"tick {_world.Tick}");
        }
    }

    [TestMethod]
    public void ACameraAndItsFocusStayWhereTheyWereWhenSomebodyIsGone()
    {
        _timelines = """
            { "id": "t", "seconds": 5, "entries": [
              { "time": 0, "look": "other", "from": { "of": "other", "forward": -3 }, "focus": { "on": "other" }, "flight": { "seconds": 1, "start": { "look": "far", "from": { "of": "other", "up": 9 } } } }] }
            """;
        Start("""
            { "id": "a", "roles": { "guard": { "optional": true }, "activator": {} }, "takesCamera": "activator", "steps": [{ "timeline": "t", "cast": { "other": "guard" } }] }
            """);
        ScenesView view = new(_scenes, static (world, thing) => world.TryGetPlace(thing, out NavigationPlace place) ? place.Position : null);
        List<SceneShot> shots = [];
        Play("a");
        Run(3);
        view.FindShots(_world.View, _hero, shots);
        SceneShot before = Assert.ContainsSingle(shots);
        Assert.AreEqual((new Vector3(10, 0, 0), 9f), (before.Point.Focus!.Value.On!.Value, before.Start!.Value.From!.Value.Y));

        _world.Remove(Find("guard"));
        _world.Step();
        _world.Step();
        view.FindShots(_world.View, _hero, shots);

        Assert.AreEqual((before.Point, before.Start), (Assert.ContainsSingle(shots).Point, shots[0].Start));
        Assert.IsNotNull(shots[0].Flight);
        Assert.IsEmpty(_warnings);
    }

    private ShotPose RunTo(int look, float elapsed, out List<SceneShot> found)
    {
        ScenesView view = new(_scenes, static (_, _) => null);
        List<SceneShot> shots = [];
        List<long> begun = [];
        RunUntil(() =>
        {
            view.FindShots(_world.View, _friend, shots);
            foreach (SceneShot shot in shots)
            {
                if (shot.Flight is not null && !begun.Contains(shot.Since))
                {
                    begun.Add(shot.Since);
                }
            }
            return begun.Count == look && shots[^1].Elapsed >= elapsed - 1e-4f;
        });
        found = shots;
        return new ShotCamera(new(Limits, 1, 1, 9), Limits).Follow(shots, 70, 0)!.Value;
    }

    private static readonly Presentation.Cameras.OrbitCameraSettings Limits = new() { MinDistance = 2, MaxDistance = 20, MinTilt = 0.2f, MaxTilt = 1.2f };

    [TestMethod]
    public void CameraFindsWhomTheSceneHeldLater()
    {
        Start("""
            { "id": "a", "roles": { "captain": {}, "activator": { "held": false } }, "takesCamera": "captain", "waits": 3, "steps": [
              { "wait": 0.5 }, { "hold": "activator" }, { "look": "activator", "seconds": 2 }] }
            """);
        _world.Request(_life.Kill, new Kill(_hero));
        Run(1);
        Play("a");
        Run(3);
        _world.Request(_life.Revive, new Revive(_hero, 1));
        Run(8);

        Assert.IsTrue(_scenes.TryGetCamera(_world.View, Find("captain"), out SceneCamera camera));
        Assert.AreEqual(_hero, camera.View.At.Of);
    }

    [TestMethod]
    public void CameraOfAGroupIsWhereTheStrongestSceneLooks()
    {
        Start("""
            { "id": "a", "roles": { "activator": { "held": false }, "guard": {} }, "takesCamera": "activator",
              "steps": [{ "look": "guard", "from": "left", "seconds": 0.5 }, { "wait": 0.5 }, { "look": "right", "seconds": 1 }] },
            { "id": "b", "roles": { "activator": { "held": false } }, "takesCamera": "activator", "steps": [{ "look": "left", "seconds": 1 }] },
            { "id": "c", "priority": 1, "roles": { "activator": { "held": false } }, "takesCamera": "activator", "steps": [{ "look": "left", "seconds": 0.3 }] }
            """);
        Play("a");
        Run(8);
        Assert.IsTrue(_scenes.TryGetCamera(_world.View, _friend, out SceneCamera camera));
        Assert.AreEqual((Find("guard"), Find("left"), 0.5f), (camera.View.At.Of, camera.View.From.Of, camera.Seconds));
        Assert.AreEqual(7, _world.Tick - camera.Since);
        Assert.IsFalse(_scenes.TryGetCamera(_world.View, Find("guard"), out _));
        Assert.Contains("camera", _world.Check(new Attach(_world.Entity, new PlayScene(new("b")) { Activator = _hero }))!.Reason);

        Run(5);
        Assert.IsTrue(_scenes.TryGetCamera(_world.View, _hero, out camera));
        Assert.AreEqual(Find("right"), camera.View.At.Of);
        Play("c");
        Run(2);
        Assert.IsTrue(_scenes.TryGetCamera(_world.View, _hero, out camera));
        Assert.AreEqual(Find("left"), camera.View.At.Of);
        Run(10);
        AssertTold("c Finished", "a Finished");
        Assert.IsFalse(_scenes.TryGetCamera(_world.View, _hero, out _));
    }
}
