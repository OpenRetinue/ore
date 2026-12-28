// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Presentation.Bodies;

namespace Ore.Presentation.Tests.Bodies;

[TestClass]
public sealed class GazeMotionTests
{
    private const float Frame = 1f / 60;

    private readonly GazeMotion _motion = new(new GazeDefinition
    {
        Chest = new() { Bone = "chest" },
        Neck = new() { Bone = "neck" },
        Head = new() { Bone = "head" },
    });

    [TestMethod]
    public void TheHeadFindsItsTargetWhereverTheClipHasItAndIsNotTurnedIfTheClipLooksThereAlready()
    {
        Vector3 way = At(0.8f, 0.2f);
        Go(way, seconds: 3);

        Assert.AreEqual(0, AngleBetween(way, Show(At(0, 0))), 0.01f);
        Assert.AreEqual(0, AngleBetween(way, Show(At(0.3f, -0.6f))), 0.01f);
        Vector3 ahead = way;
        Assert.AreEqual(1, MathF.Abs(_motion.TurnChest(ref ahead).W), 1e-4f);
        Assert.AreEqual(1, MathF.Abs(_motion.TurnHead(ref ahead).W), 1e-4f);
    }

    [TestMethod]
    public void AHeadThatFollowsATargetRoundTheBodyNeverJumpsAndLooksAheadWhileItIsBehind()
    {
        Vector3 before = Show(At(0, 0));
        float largest = 0;
        // Three times round in 12 seconds.
        for (int frame = 0; frame < 720; frame++)
        {
            float round = MathF.Tau * frame / 240;
            _motion.Step(Frame, At(round, 0), turnsChest: true);
            Vector3 now = Show(At(0, 0));
            largest = MathF.Max(largest, AngleBetween(before, now));
            before = now;
        }
        Assert.IsLessThan(0.12f, largest);

        Go(At(MathF.PI, 0), seconds: 3);
        Assert.IsTrue(_motion.IsOver);
        Assert.AreEqual(0, AngleBetween(At(0, 0), Show(At(0, 0))), 0.01f);
    }

    [TestMethod]
    public void ATargetThatMovesAboutBehindTheBodyDoesNotCallTheHead()
    {
        for (int frame = 0; frame < 120; frame++)
        {
            _motion.Step(Frame, At(MathF.PI + (frame % 2 == 0 ? 0.5f : -0.5f), 0), turnsChest: true);
            Assert.IsTrue(_motion.IsOver);
        }
    }

    [TestMethod]
    public void WhatStepsUpToTheHeadIsLookedAtFromWhereItCame()
    {
        Go(At(0.5f, 0), seconds: 3);
        for (int frame = 0; frame < 60; frame++)
        {
            _motion.Step(Frame, At(frame, 0) * 0.1f, turnsChest: true);
        }

        Assert.AreEqual(0, AngleBetween(At(0.5f, 0), Show(At(0, 0))), 0.01f);
    }

    [TestMethod]
    public void ABodyThatComesIntoViewLooksThereInItsFirstFrame()
    {
        _motion.Reset(cuts: true);
        _motion.Step(Frame, At(0.5f, 0), turnsChest: true);

        Assert.AreEqual(0, AngleBetween(At(0.5f, 0), Show(At(0, 0))), 0.01f);
    }

    [TestMethod]
    [DataRow(null, 0f)]
    [DataRow(0.1f, 0.1f)]
    [DataRow(0.5f, 0.35f)]
    [DataRow(1f, 0.35f)]
    public void TheChestTakesAsMuchOfTheTurnAsIsAskedForDuringAClipToo(float? chest, float expected)
    {
        Go(At(1, 0), seconds: 3, turnsChest: false, chest);

        Assert.AreEqual(expected, ChestYaw(), 1e-3f);
        Assert.AreEqual(0, AngleBetween(At(1, 0), Show(At(0, 0))), 0.01f);
    }

    [TestMethod]
    public void TheChestGoesSoftlyFromOneShareToTheNextAndStopsSoftlyAtItsLimit()
    {
        Go(At(1, 0), seconds: 3);
        float before = ChestYaw();
        float speed = 0;
        foreach ((bool turnsChest, float? chest, float expected) in new (bool, float?, float)[] { (true, 1, 0.35f), (false, 1, 0.35f), (false, 0.1f, 0.1f), (false, null, 0), (true, null, 0.2f) })
        {
            for (int frame = 0; frame < 180; frame++)
            {
                _motion.Step(Frame, At(1, 0), turnsChest, chest);
                float now = ChestYaw();
                Assert.AreEqual(speed, (now - before) / Frame, 0.3f, $"{expected}, frame {frame}");
                (speed, before) = ((now - before) / Frame, now);
            }
            Assert.AreEqual(expected, before, 1e-3f);
        }
    }

    private float ChestYaw()
    {
        Vector3 ahead = At(0, 0);
        _motion.TurnChest(ref ahead);
        return MathF.Atan2(ahead.X, ahead.Z);
    }

    private void Go(Vector3 way, float seconds, bool turnsChest = true, float? chest = null)
    {
        for (float at = 0; at < seconds; at += Frame)
        {
            _motion.Step(Frame, way, turnsChest, chest);
        }
    }

    private Vector3 Show(Vector3 ahead)
    {
        _motion.TurnChest(ref ahead);
        _motion.TurnNeck(ref ahead);
        _motion.TurnHead(ref ahead);
        return ahead;
    }

    private static Vector3 At(float yaw, float pitch) => new(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));

    private static float AngleBetween(Vector3 one, Vector3 other) => MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(one), Vector3.Normalize(other)), -1, 1));
}
