// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Presentation.Bodies;

namespace Ore.Presentation.Tests.Bodies;

[TestClass]
public sealed class ReachMotionTests
{
    private const float Frame = 1f / 60;
    private const float Length = 0.55f;

    private static readonly Vector3 Shoulder = new(0.2f, 1.45f, 0);

    // The left arm spread to the side, with the palm down and bones that have the axes of the body.
    private static readonly ArmPose Spread = new(Shoulder, Shoulder + new Vector3(0.3f, 0, 0), Shoulder + new Vector3(Length, 0, 0), Quaternion.Identity, Quaternion.Identity, Quaternion.Identity);
    private static readonly Vector3 Knuckles = Spread.Wrist + new Vector3(0.1f, 0, 0);

    private readonly ReachMotion _motion = new(BodySide.Left, Spread, Knuckles);
    private ArmPose _clip = Hanging();

    [TestMethod]
    [DataRow(0.1f, 1.3f, 0.35f)]
    [DataRow(0.35f, 1.0f, 0.2f)]
    [DataRow(0.0f, 1.75f, 0.25f)]
    [DataRow(0.5f, 1.5f, 0.1f)]
    public void ThePalmComesToThePlaceWithTheElbowDownOrBack(float x, float y, float z)
    {
        Vector3 goal = new(x, y, z);
        ArmPose arm = Go(goal, seconds: 3);

        Assert.AreEqual(0, Vector3.Distance(goal, PalmOf(arm)), 0.005f);
        Vector3 straight = Vector3.Lerp(arm.Shoulder, arm.Wrist, Vector3.Distance(arm.Shoulder, arm.Elbow) / (Vector3.Distance(arm.Shoulder, arm.Elbow) + Vector3.Distance(arm.Elbow, arm.Wrist)));
        Vector3 bend = arm.Elbow - straight;
        Assert.IsLessThan(0f, bend.Y - MathF.Max(bend.Z, 0), $"{bend}");
        Assert.AreEqual(0.3f, Vector3.Distance(arm.Shoulder, arm.Elbow), 1e-4f);
    }

    [TestMethod]
    public void APalmThatTurnsToAThingStaysAwayFromItWithTheFingersUpAndOneThatDoesNotIsBentAsInTheClip()
    {
        Vector3 goal = Shoulder + new Vector3(0, 0, 0.55f);
        ArmPose arm = Go(goal, seconds: 3, distance: 0.2f, turnsPalm: true);
        Assert.AreEqual(0.2f, Vector3.Distance(goal, PalmOf(arm)), 0.01f);
        Assert.IsGreaterThan(0.85f, NormalOf(arm).Z, $"{NormalOf(arm)}");
        Assert.IsGreaterThan(0.85f, Vector3.Transform(Vector3.UnitX, arm.Hand).Y);

        arm = Go(goal, seconds: 3, distance: 0.2f);
        Assert.AreEqual(1, MathF.Abs(Quaternion.Dot(arm.Lower, arm.Hand)), 1e-3f);
        Assert.IsLessThan(-0.85f, NormalOf(arm).X, "With the arm ahead the palm shows to the middle.");
    }

    [TestMethod]
    public void AnArmThatIsTooShortGetsStraightWithoutAJerk()
    {
        Vector3 before = default;
        float speed = 0;
        float mostChange = 0;
        for (int frame = -60; frame < 240; frame++)
        {
            ArmPose arm = Step(Shoulder + new Vector3(0, 0, 0.4f + (MathF.Max(frame, 0) * 0.002f)));
            float now = Vector3.Distance(before, arm.Elbow);
            mostChange = frame > 1 ? MathF.Max(mostChange, MathF.Abs(now - speed)) : 0;
            (before, speed) = (arm.Elbow, now);
        }
        Assert.IsLessThan(0.0015f, mostChange);
        Assert.IsGreaterThan(Length * 0.98f, Vector3.Distance(Step(Shoulder + new Vector3(0, 0, 3)).Wrist, Shoulder));
    }

    [TestMethod]
    public void AThingThatGoesRoundTheBodyIsLetGoBehindItAndNeverThrowsTheArm()
    {
        float largest = 0;
        bool letGo = false;
        ArmPose before = Step(Round(0));
        for (int frame = 1; frame < 720; frame++)
        {
            ArmPose now = Step(Round(MathF.Tau * frame / 240));
            letGo |= _motion.IsOver;
            largest = MathF.Max(largest, Vector3.Distance(before.Wrist, now.Wrist));
            before = now;
        }
        Assert.IsTrue(letGo);
        // It is 4 metres a second, while the thing goes round at 1.
        Assert.IsLessThan(0.07f, largest);

        static Vector3 Round(float angle) => new(0.45f * MathF.Sin(angle), 1.3f, 0.45f * MathF.Cos(angle));
    }

    [TestMethod]
    public void TheHandIsWhereAThingMovesAndGoesOverSoftlyToOneThatJumps()
    {
        Vector3 at = new(0.4f, 1.2f, 0.3f);
        Go(at, seconds: 3);
        for (int frame = 0; frame < 30; frame++)
        {
            at.X -= 1.5f * Frame;
            at.X = MathF.Max(at.X, 0);
            Assert.AreEqual(0, Vector3.Distance(at, PalmOf(Step(at))), 0.01f);
        }
        Vector3 before = PalmOf(Step(at));
        at = new Vector3(0.45f, 1.7f, 0.2f);
        float largest = 0;
        for (int frame = 0; frame < 90; frame++)
        {
            Vector3 now = PalmOf(Step(at));
            largest = MathF.Max(largest, Vector3.Distance(before, now));
            before = now;
        }
        Assert.IsLessThan(0.07f, largest);
        Assert.AreEqual(0, Vector3.Distance(at, before), 0.01f);
    }

    [TestMethod]
    public void AShoulderThatAClipMovesAtOnceLeavesTheHandWhereItIs()
    {
        Vector3 goal = new(0.25f, 1.2f, 0.3f);
        Go(goal, seconds: 3);
        Vector3 moved = new(-0.05f, -0.2f, 0.05f);
        _clip = _clip with { Shoulder = _clip.Shoulder + moved, Elbow = _clip.Elbow + moved, Wrist = _clip.Wrist + moved };

        Assert.AreEqual(0, Vector3.Distance(goal, PalmOf(Step(goal)) + moved), 0.01f);
    }

    [TestMethod]
    public void AnArmThatSwaysInItsClipGoesOverHeadAndBackWithoutChangingSides()
    {
        Vector3 up = Shoulder + new Vector3(0, 0.5f, 0.02f);
        ArmPose before = _clip;
        float largest = 0;
        for (int frame = 0; frame < 240; frame++)
        {
            _clip = Hanging(0.3f * MathF.Sin(frame * 0.4f));
            ArmPose now = Step(frame is > 10 and < 120 ? up : null);
            largest = MathF.Max(largest, Vector3.Distance(before.Wrist, now.Wrist));
            before = now;
        }
        Assert.IsTrue(_motion.IsOver);
        Assert.IsLessThan(0.12f, largest);
    }

    [TestMethod]
    public void ABodyThatComesIntoViewReachesInItsFirstFrame()
    {
        _motion.Reset(cuts: true);

        Assert.AreEqual(0, Vector3.Distance(new Vector3(0.2f, 1.2f, 0.35f), PalmOf(Step(new Vector3(0.2f, 1.2f, 0.35f)))), 0.005f);
    }

    private ArmPose Go(Vector3 goal, float seconds, float distance = 0, bool turnsPalm = false)
    {
        ArmPose arm = _clip;
        for (float at = 0; at < seconds; at += Frame)
        {
            arm = Step(goal, distance, turnsPalm);
        }
        return arm;
    }

    private ArmPose Step(Vector3? goal, float distance = 0, bool turnsPalm = false)
    {
        (Quaternion upper, Quaternion lower, Quaternion hand) = _motion.Step(Frame, _clip, goal, distance, turnsPalm);
        return Pose(upper, lower, hand);
    }

    private static ArmPose Pose(Quaternion upper, Quaternion lower, Quaternion hand)
    {
        Vector3 elbow = Shoulder + Vector3.Transform(Spread.Elbow - Spread.Shoulder, upper);
        return new(Shoulder, elbow, elbow + Vector3.Transform(Spread.Wrist - Spread.Elbow, lower), upper, lower, hand);
    }

    private static ArmPose Hanging(float swing = 0)
    {
        Quaternion down = Quaternion.CreateFromAxisAngle(Vector3.UnitX, swing) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2);
        return Pose(down, down, down);
    }

    private static Vector3 NormalOf(in ArmPose arm) => Vector3.Transform(-Vector3.UnitY, arm.Hand);

    // 8 cm along the hand and 2.5 below it.
    private static Vector3 PalmOf(in ArmPose arm) => arm.Wrist + Vector3.Transform(new Vector3(0.08f, -0.025f, 0), arm.Hand);
}
