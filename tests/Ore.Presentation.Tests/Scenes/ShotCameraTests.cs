// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content.Tests;
using Ore.Narrative.Scenes;
using Ore.Presentation.Cameras;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Presentation.Tests.Scenes;

[TestClass]
public sealed class ShotCameraTests
{
    private static readonly OrbitCameraSettings Player = new() { MinDistance = 2, MaxDistance = 20, MinTilt = 0.2f, MaxTilt = 1.2f };

    private readonly OrbitCamera _camera = new(Player, 1, 0.8f, 10);

    public ShotCameraTests() => _camera.Update(new(5, 0, 5), 0);

    // It is nearer, higher and flatter than the player may be.
    [TestMethod]
    public void ItStandsWhereTheShotSaysAndFliesBackToThePlayer()
    {
        CameraPose own = _camera.Pose;
        ShotCamera camera = new(_camera, Player);
        SceneShot shot = new(default, new(new(0, 30, 1), new(0, 30, 0), 50), 3, 0, Returns: new SceneFlight { Seconds = 2 });

        Assert.IsNull(camera.Follow([], 70, 0.1f));
        ShotPose pose = camera.Follow([shot], 70, 0.1f)!.Value;

        Assert.AreEqual((new Vector3(0, 30, 0), 50f), (pose.Position, pose.FieldOfView));
        AssertClose(Vector3.UnitZ, Direction(pose));
        Assert.AreEqual(own, _camera.Pose);

        ShotPose half = camera.Follow([], 70, 1)!.Value;
        AssertClose((own.Position + pose.Position) / 2, half.Position);
        Assert.AreEqual(60, half.FieldOfView, 1e-3f);
        Assert.IsNull(camera.Follow([], 70, 1));
        Assert.IsFalse(camera.IsOn);
    }

    [TestMethod]
    public void AnotherWorldHasNoWayBackFromTheOneBefore()
    {
        GameSetup setup = new(new MemoryContentFiles());
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out _));
        ShotCamera camera = new(_camera, Player);
        camera.Attach(new World(schema, ticksPerSecond: 10, seed: 1));
        camera.Follow([new(default, new(new(0, 30, 1), new(0, 30, 0)), 3, 0, Returns: new SceneFlight { Seconds = 2 })], 70, 0.1f);

        camera.Attach(new World(schema, ticksPerSecond: 10, seed: 1));

        Assert.IsFalse(camera.IsOn);
        Assert.IsNull(camera.Follow([], 70, 0.1f));
    }

    [TestMethod]
    public void WithoutAPlaceItLooksFromTheSideOfThePlayerAndGoesThereSoftly()
    {
        ShotCamera camera = new(_camera, Player with { FocusLag = 0.5f });
        SceneShot shot = new(default, new(new(15, 0, 5)), 3, 0);

        Vector3 way = camera.Follow([shot], 70, 0.1f)!.Value.Position - _camera.Pose.Position;
        Assert.IsTrue(way.X is > 0 and < 5, $"{way}");

        for (int frame = 0; frame < 100; frame++)
        {
            way = camera.Follow([shot], 70, 0.1f)!.Value.Position - _camera.Pose.Position;
        }
        AssertClose(new(10, 0, 0), way);
    }

    // The points lie unevenly, and at the last the camera only turns.
    [TestMethod]
    public void ThroughSeveralPointsItGoesEvenlyAndTurnsOnTheSpot()
    {
        List<ShotPose> poses = Fly([new(new(2, 0, 10), new(2, 0, 0)), new(new(10, 0, 5), new(10, 0, 0))], new(new(30, 0, 0), new(10, 0, 0)));

        AssertClose(Vector3.Zero, poses[0].Position);
        AssertClose(new(10, 0, 0), poses[^1].Position);
        AssertClose(Vector3.UnitX, Direction(poses[^1]));
        Assert.IsLessThan(0.05f, poses.Min(static pose => Vector3.Distance(pose.Position, new(2, 0, 0))));
        Assert.IsLessThan(10.01f, poses.Max(static pose => pose.Position.X));
        List<float> steps = [.. poses.Zip(poses.Skip(1), static (one, two) => Vector3.Distance(one.Position, two.Position) + AngleBetween(one, two))];
        Assert.IsLessThan(1.5f * steps.Average(), steps.Max());
    }

    [TestMethod]
    public void ThroughAPointItTurnsWithoutACorner()
    {
        List<ShotPose> poses = Fly([new(new(20, 0, 0), new(10, 0, 0))], new(new(30, 0, 0), new(20, 0, 0)));

        List<float> turns = [.. poses.Zip(poses.Skip(1), AngleBetween)];
        Assert.IsLessThan(0.2f * turns.Max(), turns.Zip(turns.Skip(1), static (one, two) => MathF.Abs(one - two)).Max());
    }

    // The second leans over the half turn, so the short way round is through it.
    [TestMethod]
    public void ItLeansTheShortWayRound()
    {
        ShotPoint to = new(new(10, 0, 10), new(10, 0, 0));
        Assert.AreEqual(5, LeanOf(Fly([], to with { Roll = 10 })[100]), 0.01f);

        List<ShotPose> poses = Fly([to with { Roll = 170 }], to with { At = new(20, 0, 10), From = new(20, 0, 0), Roll = -170 });
        Assert.IsGreaterThan(160, poses.Where(static pose => pose.Position.X > 10).Min(static pose => MathF.Abs(LeanOf(pose))));
        Assert.AreEqual(-170, LeanOf(poses[^1]), 0.01f);
    }

    // The camera is slow, then goes seven metres in a second, and is slow again.
    [TestMethod]
    [DataRow(Easing.Linear)]
    [DataRow(Easing.In)]
    [DataRow(Easing.Out)]
    [DataRow(Easing.InOut)]
    public void ItIsAtAPointWhenItSaysAndNeverJerksOrTurnsBack(Easing easing)
    {
        const int Frames = 600;
        ShotCamera camera = new(_camera, Player);
        SceneFlight flight = new() { Seconds = 10, Easing = easing };
        ShotPoint[] through = [Along(1) with { ShareOfTime = 0.4f }, Along(2) with { ShareOfTime = 0.5f }, Along(9) with { ShareOfTime = 0.6f }];
        List<float> way = [.. Enumerable.Range(0, Frames + 1).Select(frame => frame / 60f).Select(elapsed => camera.Follow(
            [new(default, Along(0), 0, elapsed), new(default, Along(10), 0, elapsed, flight, through)], 70, 0)!.Value.Position.X)];

        foreach ((int seconds, float at) in new[] { (0, 0f), (4, 1f), (5, 2f), (6, 9f), (10, 10f) })
        {
            Assert.AreEqual(at, way[seconds * 60], 1e-3f);
        }
        List<float> steps = [.. way.Zip(way.Skip(1), static (one, two) => two - one)];
        Assert.IsGreaterThan(-1e-5f, steps.Min());
        Assert.IsLessThan(0.1f * steps.Max(), steps.Zip(steps.Skip(1), static (one, two) => MathF.Abs(two - one)).Max());
        Assert.AreEqual(easing is Easing.In or Easing.InOut, steps[0] < 0.1f * way[60] / 60, "It begins at rest.");
        Assert.AreEqual(easing is Easing.Out or Easing.InOut, steps[^1] < 0.1f * (10 - way[^61]) / 60, "It ends at rest.");

        static ShotPoint Along(float x) => new(new(x, 0, 10), new(x, 0, 0));
    }

    [TestMethod]
    public void APointWithoutATimeSharesThatOfItsNeighboursByTheWay()
    {
        ShotPoint Along(float x) => new(new(x, 0, 10), new(x, 0, 0));
        List<ShotPose> poses = Fly([Along(1), Along(4) with { ShareOfTime = 0.8f }], Along(10));
        Assert.AreEqual(1, poses[40].Position.X, 0.01f);
        Assert.AreEqual(4, poses[160].Position.X, 0.01f);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(0.5f)]
    public void ThroughAPointItZoomsEvenly(float? at)
    {
        ShotPoint Seen(float fieldOfView) => new(new(0, 0, 10), Vector3.Zero, fieldOfView);
        List<ShotPose> poses = Fly([Seen(50) with { ShareOfTime = at }], Seen(30));

        Assert.AreEqual(60, poses[50].FieldOfView, 0.1f);
        Assert.AreEqual(50, poses[100].FieldOfView, 0.1f);
        Assert.AreEqual(40, poses[150].FieldOfView, 0.1f);
    }

    // The camera looks along +Z from the origin, so what is sharp is as far away as its Z says.
    [TestMethod]
    public void TheFocusGoesFromOneToTheOtherWhileBothMoveAndLeavesWithTheShot()
    {
        ShotCamera camera = new(_camera, Player);
        ShotPoint view = new(new(0, 0, 10), Vector3.Zero);
        SceneFlight flight = new() { Seconds = 2 };
        ShotPose At(float elapsed, float near, float far) => camera.Follow(
            [new(default, view with { Focus = new(new(3, 0, near), 0, 0.2f) }, 0, elapsed),
                new(default, view with { Focus = new(new(-1, 0, far), 0, 0.6f) }, 0, elapsed, flight, Returns: flight)], 70, 0)!.Value;

        Assert.AreEqual(0.2f, At(0, 2, 20).Blur);
        Assert.AreEqual(3, At(0, 3, 20).FocusDistance!.Value, 1e-4f);
        Assert.AreEqual(14, At(1, 4, 24).FocusDistance!.Value, 1e-4f);
        Assert.AreEqual(0.4f, At(1, 4, 24).Blur, 1e-4f);
        Assert.AreEqual(26, At(3, 4, 26).FocusDistance!.Value, 1e-4f);

        Assert.AreEqual(0.3f, camera.Follow([], 70, 1)!.Value.Blur, 1e-4f);
        Assert.IsNull(camera.Follow([new(default, view, 9, 0)], 70, 0)!.Value.FocusDistance);
        Assert.AreEqual(4, camera.Follow([new(default, view with { Focus = new(null, 4, 1) }, 9, 0)], 70, 0)!.Value.FocusDistance);
    }

    [TestMethod]
    public void AFlightWithAStartBeginsThereAndZoomsInItsOwnTime()
    {
        ShotPoint Along(float x, float fieldOfView) => new(new(x, 0, 10), new(x, 0, 0), fieldOfView);
        ShotCamera camera = new(_camera, Player);
        SceneFlight flight = new() { Seconds = 4, Zoom = new() { After = 1, Seconds = 2 } };
        ShotPose At(float elapsed) => camera.Follow(
            [new(default, Along(-50, 90), 0, elapsed), new(default, Along(8, 40), 0, elapsed, flight, [Along(4, 170)]) { Start = Along(0, 60) }], 70, 0)!.Value;

        foreach ((float elapsed, float x, float fieldOfView) in new[] { (0f, 0f, 60f), (1f, 2f, 60f), (2f, 4f, 50f), (3f, 6f, 40f), (4f, 8f, 40f) })
        {
            ShotPose pose = At(elapsed);
            Assert.AreEqual(x, pose.Position.X, 0.01f);
            Assert.AreEqual(fieldOfView, pose.FieldOfView, 0.01f);
        }
    }

    [TestMethod]
    public void ItFliesFromStraightDownToStraightUp()
    {
        List<ShotPose> poses = Fly([new(new(0, -10, 0), Vector3.Zero)], new(new(0, 10, 0), Vector3.Zero));

        AssertClose(Vector3.UnitY, Direction(poses[^1]));
        Assert.IsLessThan(0.01f, poses.Min(static pose => Vector3.Distance(Direction(pose), -Vector3.UnitY)));
        Assert.IsTrue(poses.TrueForAll(static pose => MathF.Abs(pose.Orientation.Length() - 1) < 1e-4f), "Each is a turn.");
        Assert.IsLessThan(0.1f, poses.Zip(poses.Skip(1), AngleBetween).Max());
    }

    // Degrees to the right, from the right hand of the camera, which looks along the ground.
    private static float LeanOf(ShotPose pose) => float.RadiansToDegrees(
        MathF.Atan2(-Vector3.Transform(Vector3.UnitX, pose.Orientation).Y, Vector3.Transform(Vector3.UnitY, pose.Orientation).Y));

    private List<ShotPose> Fly(IReadOnlyList<ShotPoint> through, ShotPoint to)
    {
        ShotCamera camera = new(_camera, Player);
        SceneFlight flight = new() { Seconds = 1 };
        return [.. Enumerable.Range(0, 201).Select(part => part / 200f).Select(elapsed => camera.Follow(
            [new(default, new(new(0, 0, 10), Vector3.Zero), 0, elapsed), new(default, to, 0, elapsed, flight, through)], 70, 0)!.Value)];
    }

    private static Vector3 Direction(ShotPose pose) => Vector3.Transform(-Vector3.UnitZ, pose.Orientation);

    private static float AngleBetween(ShotPose one, ShotPose two) => MathF.Atan2(Vector3.Cross(Direction(one), Direction(two)).Length(), Vector3.Dot(Direction(one), Direction(two)));

    private static void AssertClose(Vector3 expected, Vector3 actual) => Assert.IsLessThan(0.01f, Vector3.Distance(expected, actual), $"{actual}");
}
