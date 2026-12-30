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

    private static readonly GazeDefinition Person = new()
    {
        Chest = new() { Bone = "chest" },
        Neck = new() { Bone = "neck" },
        Head = new() { Bone = "head" },
        Eyes = [new() { Bone = "eye" }],
    };

    private readonly GazeMotion _motion = new(Person);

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

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheEyesGoFirstTheHeadWaitsAndALargeTurnTakesLongerThanASmallOne(bool isFromAnother)
    {
        (float start, float end, float eyes) small = Time(new(Person), 0.35f, isFromAnother);
        (float start, float end, float eyes) large = Time(new(Person), 1.4f, isFromAnother);

        Assert.IsTrue(small.start is > 0.15f and < 0.3f, $"{small}");
        Assert.IsTrue(large.start is > 0.15f and < 0.3f, $"{large}");
        Assert.IsLessThan(0.1f, small.eyes);
        Assert.IsGreaterThan(small.end + 0.2f, large.end);
    }

    [TestMethod]
    public void ABodyTurnsAndLetsGoAsItsDefinitionSaysAndDiffersALittleFromOthersInTheSameWayEachTime()
    {
        GazeDefinition heavy = Person with { WaitSeconds = 0.4f, LagSeconds = 0.5f, MostRadiansPerSecond = 1, LetsGoRadians = 1 };
        (float start, float end, float _) = Time(new(heavy), 0.8f);
        (float start, float end, float eyes) person = Time(new(Person), 0.8f);
        (float start, float end, float eyes) quick = Time(new(Person, temper: 0), 0.8f);
        (float start, float end, float eyes) calm = Time(new(Person, temper: 1), 0.8f);

        Assert.IsGreaterThan(0.4f, start);
        Assert.IsGreaterThan(person.end + 0.8f, end);
        Assert.IsGreaterThan(quick.start + 0.05f, calm.start);
        Assert.IsGreaterThan(quick.end + 0.1f, calm.end);
        Assert.AreEqual(calm, Time(new(Person, temper: 1), 0.8f));
        GazeMotion motion = new(heavy);
        motion.Step(Frame, At(1.1f, 0), turnsChest: true);
        Assert.IsTrue(motion.IsOver);
    }

    [TestMethod]
    public void AHeadNeverJerksWhenItsTargetChangesDuringTheWaitIsLetGoOrPassesItsLimit()
    {
        float before = 0;
        float speed = 0;
        // The last one goes on past the limits of the bones, without the chest.
        foreach ((float yaw, float seconds) in new[] { (1.2f, 0.4f), (-1.2f, 0.05f), (0.6f, 0.5f), (3, 0.2f), (-1, 0.1f), (1, 2), (0, 2) })
        {
            int frames = (int)MathF.Round(seconds / Frame);
            for (int frame = 0; frame < frames; frame++)
            {
                float at = yaw == 0 ? 1 + (frame * Frame * 0.5f) : yaw;
                _motion.Step(Frame, At(at, 0), turnsChest: false, isNew: frame == 0 && yaw != 0);
                Vector3 ahead = Show(At(0, 0));
                float now = MathF.Atan2(ahead.X, ahead.Z);
                Assert.AreEqual(speed, (now - before) / Frame, 0.4f, $"{yaw}, frame {frame}");
                (speed, before) = ((now - before) / Frame, now);
            }
        }
    }

    [TestMethod]
    public void AHeadDoesNotWaitForEachMovementOfTheSameTarget()
    {
        Go(At(0, 0), seconds: 1);
        for (int frame = 1; frame <= 60; frame++)
        {
            _motion.Step(Frame, At(frame * Frame, 0), turnsChest: true);
        }

        // It is behind by its lag.
        Vector3 ahead = Show(At(0, 0));
        Assert.AreEqual(0.75f, MathF.Atan2(ahead.X, ahead.Z), 0.02f);
    }

    // The seconds until the head has set off and until it has 90 % of the turn, and those until the eyes are nearly as far to the side as they go.
    private static (float Start, float End, float Eyes) Time(GazeMotion motion, float yaw, bool isFromAnother = false)
    {
        for (int frame = 0; isFromAnother && frame < 120; frame++)
        {
            motion.Step(Frame, At(0, 0), turnsChest: true);
        }
        (float start, float end, float eyes) = (0, 0, 0);
        for (int frame = 1; end == 0 && frame < 600; frame++)
        {
            motion.Step(Frame, At(yaw, 0), turnsChest: true, isNew: frame == 1);
            Vector3 ahead = At(0, 0);
            motion.TurnChest(ref ahead);
            motion.TurnNeck(ref ahead);
            motion.TurnHead(ref ahead);
            float turned = MathF.Atan2(ahead.X, ahead.Z) / yaw;
            motion.TurnEye(0, ref ahead);
            eyes = eyes == 0 && MathF.Atan2(ahead.X, ahead.Z) > 0.7f * MathF.Min(yaw, 0.4f) ? frame * Frame : eyes;
            start = start == 0 && turned > 0.02f ? frame * Frame : start;
            end = turned >= 0.9f ? frame * Frame : 0;
        }
        return (start, end, eyes);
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
