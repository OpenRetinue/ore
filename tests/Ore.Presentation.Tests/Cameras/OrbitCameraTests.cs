// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Presentation.Cameras;

namespace Ore.Presentation.Tests.Cameras;

[TestClass]
public sealed class OrbitCameraTests
{
    private static readonly OrbitCameraSettings Settings = new()
    {
        MinDistance = 2,
        MaxDistance = 20,
        MinTilt = 0.2f,
        MaxTilt = MathF.PI / 2,
        FocusLag = 0.2f,
        TurnLag = 0.1f,
        ZoomLag = 0.1f,
    };

    [TestMethod]
    public void ItLooksAtThePointFromItsDistance()
    {
        OrbitCamera camera = new(Settings, facing: MathF.PI / 2, tilt: MathF.PI / 6, distance: 10);

        camera.Update(new(1, 2, 3), 0);

        CameraPose pose = camera.Pose;
        AssertNear(new(1 - (10 * MathF.Cos(MathF.PI / 6)), 7, 3), pose.Position);
        AssertNear(Vector3.Normalize(pose.Focus - pose.Position), Vector3.Transform(-Vector3.UnitZ, pose.Orientation));
        Assert.AreEqual(0, Vector3.Transform(Vector3.UnitX, pose.Orientation).Y, 1e-5f);
    }

    [TestMethod]
    public void StraightDownItsFacingIsUpInThePicture()
    {
        OrbitCamera camera = new(Settings, facing: MathF.PI / 2, tilt: MathF.PI / 2, distance: 10);

        camera.Update(default, 0);

        AssertNear(new(0, 10, 0), camera.Pose.Position);
        AssertNear(Vector3.UnitX, Vector3.Transform(Vector3.UnitY, camera.Pose.Orientation));
    }

    [TestMethod]
    public void HowItFollowsDoesNotDependOnTheLengthOfTheFrames()
    {
        CameraPose expected = Walk(_ => 1 / 240f);

        foreach (Func<int, float> frame in new Func<int, float>[] { _ => 1 / 30f, _ => 1 / 60f, i => i % 2 == 0 ? 1 / 100f : 1 / 25f })
        {
            AssertNear(expected.Focus, Walk(frame).Focus);
        }

        // For a second one way, then for half a second another way.
        static CameraPose Walk(Func<int, float> frame)
        {
            OrbitCamera camera = new(Settings, 0, 0.5f, 10);
            camera.Update(default, 0);
            Vector3 place = default;
            foreach ((Vector3 velocity, float seconds) in new[] { (new Vector3(5, 0, 0), 1f), (new Vector3(0, 1, -5), 0.5f) })
            {
                float left = seconds;
                for (int i = 0; left > 1e-5f; i++)
                {
                    float step = Math.Min(left, frame(i));
                    place += velocity * step;
                    camera.Update(place, step);
                    left -= step;
                }
            }
            return camera.Pose;
        }
    }

    [TestMethod]
    public void ItStaysBehindAWalkerByItsLag()
    {
        OrbitCamera camera = new(Settings, 0, 0.5f, 10);
        camera.Update(default, 0);

        for (int i = 1; i <= 120; i++)
        {
            camera.Update(new(5 * i / 60f, 0, 0), 1 / 60f);
        }

        Assert.AreEqual(10 - (5 * Settings.FocusLag), camera.Pose.Focus.X, 0.001f);
    }

    [TestMethod]
    [DataRow(4f)]
    [DataRow(40f)]
    public void ToAnotherPointItGlidesInTheSameTimeWithoutAJerkAndWithoutGoingPastIt(float distance)
    {
        OrbitCamera camera = new(Settings, 0, 0.5f, 10);
        camera.Update(default, 0);

        List<float> steps = [];
        float last = 0;
        for (int i = 0; i < 120; i++)
        {
            camera.Update(new(distance, 0, 0), 1 / 120f);
            steps.Add((camera.Pose.Focus.X - last) / distance);
            last = camera.Pose.Focus.X;
            if (i == (int)(2.4f * Settings.FocusLag * 120) - 1)
            {
                Assert.AreEqual(0.95f, last / distance, 0.02f);
            }
        }

        Assert.AreEqual(distance, last, distance * 0.001f);
        Assert.IsTrue(steps.TrueForAll(step => step >= -1e-5f));
        Assert.IsLessThan(steps.Max() / 5, steps[0]);
    }

    [TestMethod]
    public void BeyondTheDistanceForACutItIsThereAtOnceAndKeepsTheView()
    {
        OrbitCamera camera = new(Settings with { CutDistance = 15 }, 0, 0.5f, 10);
        camera.Update(default, 0);
        camera.Turn(1, 0);

        camera.Update(new(14, 0, 0), 1 / 60f);
        Assert.IsLessThan(7, camera.Pose.Focus.X);
        camera.Update(new(-14, 0, 0), 1 / 60f);

        AssertNear(new(-14, 0, 0), camera.Pose.Focus);
        Assert.IsLessThan(0.9f, camera.Pose.Facing);
    }

    [TestMethod]
    public void TheViewStaysWithinTheLimitsAlsoWhenTheyChange()
    {
        OrbitCamera camera = new(Settings, 0, 0.5f, 10);
        camera.Update(default, 0);
        for (int i = 0; i < 200; i++)
        {
            camera.Turn(0, i < 100 ? 0.3f : -0.3f);
            camera.Zoom(i < 100 ? 1.5f : 0.5f);
            camera.Update(default, 1 / 30f);
            Assert.IsTrue(camera.Pose.Tilt >= Settings.MinTilt && camera.Pose.Tilt <= Settings.MaxTilt);
            Assert.IsTrue(camera.Pose.Distance >= Settings.MinDistance && camera.Pose.Distance <= Settings.MaxDistance);
        }

        camera.Settings = Settings with { MinDistance = 5 };

        Assert.AreEqual(5, camera.Distance);
    }

    [TestMethod]
    public void ToAGivenViewItTurnsTheShorterWayAlsoAfterManyTurns()
    {
        OrbitCamera camera = new(Settings, 0, 0.5f, 10);
        camera.Update(default, 0);
        for (int i = 0; i < 100; i++)
        {
            camera.Turn(0.5f, 0);
            camera.Update(default, 1 / 60f);
        }
        camera.LookFrom(3, 0.5f, 10);
        Update(camera, 120);

        camera.LookFrom(-3, 0.5f, 10);
        float turned = 0;
        for (int i = 0; i < 120; i++)
        {
            float before = camera.Pose.Facing;
            camera.Update(default, 1 / 60f);
            turned += MathF.IEEERemainder(camera.Pose.Facing - before, MathF.Tau);
        }

        Assert.AreEqual(MathF.Tau - 6, turned, 0.01f);
    }

    [TestMethod]
    public void AFrameWithoutTimeChangesNothingAndLosesNothing()
    {
        OrbitCamera camera = new(Settings, 0, 0.5f, 10);
        camera.Update(default, 0);
        CameraPose before = camera.Pose;

        camera.Update(new(1, 0, 0), 0);
        Assert.AreEqual(before, camera.Pose);
        Update(camera, 120, new(1, 0, 0));

        Assert.AreEqual(1, camera.Pose.Focus.X, 0.001f);
    }

    private static void Update(OrbitCamera camera, int frames, Vector3 focus = default)
    {
        for (int i = 0; i < frames; i++)
        {
            camera.Update(focus, 1 / 60f);
        }
    }

    private static void AssertNear(Vector3 expected, Vector3 actual) =>
        Assert.AreEqual(0, Vector3.Distance(expected, actual), 0.002f, $"{expected} and {actual}");
}
