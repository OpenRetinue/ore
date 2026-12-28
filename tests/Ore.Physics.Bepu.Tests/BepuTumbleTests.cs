// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
using System.Numerics;
using Ore.Physics.Shapes;
using Ore.Physics.Tumbling;

namespace Ore.Physics.Bepu.Tests;

[TestClass]
public sealed class BepuTumbleTests : IDisposable
{
    private const float Step = 1 / 30f;

    private static readonly Vector3 Sword = new(0.05f, 0.01f, 1.1f);

    private readonly BepuSolidGround _ground = new();

    [TestMethod]
    [DataRow(0f, 0.2f)]
    [DataRow(0f, 0.6f)]
    [DataRow(0f, 1f)]
    [DataRow(0.6f, 0.2f)]
    [DataRow(0.6f, 0.6f)]
    [DataRow(0.6f, 1f)]
    public void WhatStrikesComesBackWithTheElasticityItHas(float pitch, float elasticity)
    {
        AddPlane(0);
        for (int trial = 0; trial < 20; trial++)
        {
            float height = 0.4f + (trial * 0.05f);
            Quaternion turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);
            Vector3 corner = new(0, -0.05f, pitch > 0 ? 0.5f : 0);
            TumbleMotion motion = new(new(0, height - Vector3.Transform(corner, turn).Y, 0), turn, default, default);
            TumbleStrike strike = default;
            for (int step = 0; step < 300 && strike.Speed == 0; step++)
            {
                Assert.IsTrue(_ground.Tumble(new(new(0.1f, 0.1f, 1), elasticity, 0), [], 1 / 240f, ref motion, out strike));
            }

            float back = (motion.Velocity + Vector3.Cross(motion.AngularVelocity, Vector3.Transform(corner, motion.Orientation))).Y;
            Assert.AreEqual(MathF.Sqrt(2 * Gravity.MetersPerSecondSquared * height), strike.Speed, 0.1f);
            Assert.AreEqual(elasticity, back / strike.Speed, 0.1f, $"from {height} m");
        }
    }

    // From many turns, onto a level and onto a slope.
    [TestMethod]
    [DataRow(0f)]
    [DataRow(0.25f)]
    public void AThinBoxComesToRestFlatOnTheGroundAndNeverBelowIt(float slope)
    {
        AddPlane(slope);
        Vector3 up = Vector3.Transform(Vector3.UnitY, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, slope));
        for (int trial = 0; trial < 60; trial++)
        {
            TumbleMotion motion = Fall(Throw(trial), 240, []);

            Assert.AreEqual(Sword.Y / 2, Vector3.Dot(motion.Position, up), 0.01f, $"trial {trial}");
            Assert.AreEqual(0, Vector3.Dot(Vector3.Transform(Vector3.UnitZ, motion.Orientation), up), 0.02f, $"trial {trial}");
            Assert.IsLessThan(0.1f, motion.Velocity.Length(), $"trial {trial}");
        }
    }

    [TestMethod]
    public void ItRestsOnAnotherSolidBoxWhichTheGroundForgetsAgain()
    {
        AddPlane(0);
        SolidObstacles solid = new(_ground);
        solid.Set(7, new BoxShape(new(2, 1, 2), Quaternion.Identity), new(0, 0.5f, 0));
        TumbleMotion on = new(new(0, 1.5f, 0), Quaternion.Identity, default, new(1, 0, 0));
        TumbleMotion beside = on;
        for (int step = 0; step < 120; step++)
        {
            solid.Tumble(new(new(0.2f, 0.1f, 0.6f), 0.3f, 0.4f), [], Step, ref on, out _);
            _ground.Tumble(new(new(0.2f, 0.1f, 0.6f), 0.3f, 0.4f), [], Step, ref beside, out _);
        }

        Assert.AreEqual(1.05f, on.Position.Y, 0.01f);
        Assert.AreEqual(0.05f, beside.Position.Y, 0.01f);
        Assert.IsTrue(_ground.IsClear(new(-3, 0.5f, 0), new(3, 0.5f, 0)));
    }

    [TestMethod]
    [DoNotParallelize]
    public void TheSameFallGoesTheSameWayAndAllocatesNothingOnceWarm()
    {
        AddPlane(0);
        TumbleMotion first = Fall(Throw(3), 60, []);
        Allocations.Settle();
        long before = GC.GetAllocatedBytesForCurrentThread();
        TumbleMotion second = Fall(Throw(3), 60, []);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(first, second);
        Assert.AreEqual(0, allocated);
    }

    public void Dispose() => _ground.Dispose();

    private static TumbleMotion Throw(int trial) =>
        new(new(0, 1 + (trial * 0.03f), 0), Quaternion.CreateFromYawPitchRoll(0.3f * trial, 0.41f * trial, 0.2f * trial), default, new(2, trial % 7, 0.5f));

    private TumbleMotion Fall(TumbleMotion motion, int steps, ReadOnlySpan<SolidBox> others)
    {
        for (int step = 0; step < steps; step++)
        {
            _ground.Tumble(new(Sword, 0.3f, 0.4f), others, Step, ref motion, out _);
        }
        return motion;
    }

    private void AddPlane(float slope) => _ground.Add(
        1, [new(-50, 0, -50), new(50, 0, -50), new(50, 0, 50), new(-50, 0, 50)], [0, 2, 1, 0, 3, 2], Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, slope));
}
