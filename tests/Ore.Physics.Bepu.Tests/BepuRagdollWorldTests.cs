// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics.Ragdolls;

namespace Ore.Physics.Bepu.Tests;

[TestClass]
public sealed class BepuRagdollWorldTests : IDisposable
{
    private const float Step = 1 / 60f;

    private static readonly Quaternion Down = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI);

    private static readonly RagdollSkeleton Body = new(
        [
            new(-1, 0.12f, 0.2f, Vector3.Zero, Quaternion.Identity, 2, 0, 0, 0),
            new(0, 0.15f, 0.3f, new(0, 0.25f, 0), Quaternion.Identity, 3, 0.4f, -0.3f, 0.3f),
            new(1, 0.1f, 0.05f, new(0, 0.55f, 0), Quaternion.Identity, 1, 0.6f, -0.8f, 0.8f),
            new(0, 0.07f, 0.7f, new(0.1f, 0, 0), Down, 1.5f, 1, -0.2f, 0.2f),
            new(0, 0.07f, 0.7f, new(-0.1f, 0, 0), Down, 1.5f, 1, -0.2f, 0.2f),
        ],
        70);

    private static readonly RagdollStart Fall = new(new(0, 1.2f, 0), Quaternion.Identity, new(1, 0, 0));

    private readonly List<BepuSolidGround> _grounds = [];
    private readonly List<IRagdollWorld> _worlds = [];

    [TestMethod]
    public void ABodyFallsTheSameWayEachTimeAndComesToRestOnTheGround()
    {
        (IRagdollWorld first, IRagdollWorld second) = (Create(), Create());
        (RagdollHandle one, RagdollHandle other) = (Throw(first, Fall.Position, new(0, 0, 40)), Throw(second, Fall.Position, new(0, 0, 40)));
        int steps = 0;
        for (; steps < 600 && !first.IsSettled(one); steps++)
        {
            first.Advance(Step);
            second.Advance(Step);
        }

        Assert.IsTrue(first.IsSettled(one), "it lies still within ten seconds");
        Assert.AreSequenceEqual(Read(first, one), Read(second, other));
        Assert.IsTrue(Array.TrueForAll(Read(first, one), bone => bone.Position.Y is > -0.05f and < 0.6f), string.Join(", ", Read(first, one)));
    }

    [TestMethod]
    public void ABodyStartedAgainFromItsMotionFallsOnAsInAWorldLoadedFromIt()
    {
        IRagdollWorld live = Create();
        RagdollHandle body = Throw(live, Fall.Position, new(0, 0, 40));
        for (int step = 0; step < 20; step++)
        {
            live.Advance(Step);
        }
        live.ReadMotion(body, out RagdollMotion motion);
        live.Clear();
        body = live.Restart(Body, motion);
        IRagdollWorld loaded = Create();
        RagdollHandle again = loaded.Restart(Body, motion);

        for (int step = 0; step < 60; step++)
        {
            live.Advance(Step);
            loaded.Advance(Step);
        }

        Assert.AreSequenceEqual(Read(live, body), Read(loaded, again));
    }

    // Thirty steps a second, as in a simulation. Limits of the joints that are too stiff for that keep such a body rolling for ever.
    [TestMethod]
    public void ABodyThatIsThrownFarComesToRestToo()
    {
        IRagdollWorld world = Create();
        RagdollHandle body = world.Start(Body, new(new(-15, 1.4f, -10), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.7f), new(10, -2, 0)));
        int steps = 0;
        for (; steps < 300 && !world.IsSettled(body); steps++)
        {
            world.Advance(1 / 30f);
        }

        Assert.IsTrue(world.IsSettled(body), $"at {Read(world, body)[0].Position} after ten seconds");
    }

    // Against a wall of many small triangles, whose edges Bepu smooths with all of them that are near the body, also those that face away.
    [TestMethod]
    public void ABodyFallsAgainstAWallTheSameWayInAWorldWhereOthersHaveFallenBefore()
    {
        BepuSolidGround ground = CreateWalled();
        IRagdollWorld used = new BepuRagdollProvider().Create(ground);
        _worlds.Add(used);
        for (int fall = 0; fall < 8; fall++)
        {
            Vector3 at = new(0.4f + (0.1f * fall), 1.2f, 0.07f * fall);
            Vector3 push = new(100, 0, 20 + (5 * fall));
            using IRagdollWorld fresh = new BepuRagdollProvider().Create(ground);
            (RagdollHandle one, RagdollHandle other) = (Throw(used, at, push), Throw(fresh, at, push));
            for (int step = 0; step < 90; step++)
            {
                used.Advance(Step);
                fresh.Advance(Step);
            }

            Assert.AreSequenceEqual(Read(fresh, other), Read(used, one), $"fall {fall}");
            Assert.IsGreaterThan(1, Read(used, one)[0].Position.X, "it has come to the wall");
            used.Remove(one);
        }
    }

    public void Dispose()
    {
        foreach (IRagdollWorld world in _worlds)
        {
            world.Dispose();
        }
        foreach (BepuSolidGround ground in _grounds)
        {
            ground.Dispose();
        }
    }

    [TestMethod]
    public void AHeldBoneIsWhereItIsPulledAndGoesOnWithItsSpeedOnceItIsLetGo()
    {
        IRagdollWorld world = Create();
        RagdollHandle body = world.Start(Body, new(new(0, 3, 0), Quaternion.Identity, default));
        Vector3 at = Read(world, body)[0].Position;
        for (int step = 0; step < 120; step++)
        {
            // It hangs still for a second, longer than a body takes to fall asleep.
            at += step < 60 ? default : new Vector3(4 * Step, 0, 0);
            world.Hold(body, 0, at);
            world.Advance(Step);
            Assert.AreEqual(0, Vector3.Distance(at, Read(world, body)[0].Position), 0.02f, $"step {step}");
        }
        world.LetGo(body);
        world.LetGo(body);
        world.ReadMotion(body, out RagdollMotion motion);
        world.Advance(Step);

        Assert.AreEqual(4, motion.AsSpan()[0].Velocity.X, 0.5f);
        Assert.IsLessThan(at.Y, Read(world, body)[0].Position.Y);
    }

    // At thirty steps a second a light bone that is held is where a body that kicks would come apart.
    [TestMethod]
    [DataRow(0.05f, 0, 0.3f)]
    [DataRow(1, 0.6f, 1)]
    public void ADrivenBodyKicksAsFarAsItIsStrongAndStaysInOnePiece(float strength, float least, float most)
    {
        IRagdollWorld world = Create();
        RagdollHandle body = world.Start(Body, new(new(0, 3, 0), Quaternion.Identity, default));
        Vector3 at = Read(world, body)[2].Position;
        JointDrive[] drives = [.. Body.Bones.Select(bone => new JointDrive(bone.RestOrientation, strength))];
        float farthest = 0;
        for (int step = 0; step < 600; step++)
        {
            float kick = 0.8f * (step / 12 % 2 == 0 ? 1 : -1);
            drives[3] = new(Down * Quaternion.CreateFromAxisAngle(Vector3.UnitX, kick), strength);
            drives[4] = new(Down * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -kick), strength);
            world.Hold(body, 2, at);
            world.Drive(body, drives);
            world.Advance(1 / 30f);
            BonePose[] bones = Read(world, body);
            for (int bone = 1; bone < bones.Length; bone++)
            {
                BonePose parent = bones[Body.Bones[bone].Parent];
                Assert.AreEqual(0, Vector3.Distance(parent.Position + Vector3.Transform(Body.Bones[bone].RestPosition, parent.Orientation), bones[bone].Position), 0.03f, $"bone {bone}, step {step}");
            }
            farthest = MathF.Max(farthest, 2 * MathF.Acos(MathF.Min(1, MathF.Abs(Quaternion.Dot(bones[0].Orientation * Down, bones[3].Orientation)))));
        }
        Assert.IsTrue(farthest >= least && farthest <= most, $"{farthest}");

        // Without strength it hangs as one that never had any, and goes on as it moves.
        world.ReadMotion(body, out RagdollMotion before);
        IRagdollWorld other = Create();
        RagdollHandle limp = other.Restart(Body, before);
        for (int step = 0; step < 30; step++)
        {
            world.Drive(body, []);
            world.Hold(body, 2, at);
            other.Hold(limp, 2, at);
            world.Advance(1 / 30f);
            other.Advance(1 / 30f);
            world.ReadMotion(body, out RagdollMotion after);
            BonePose[] bones = Read(world, body);
            BonePose[] limpBones = Read(other, limp);
            for (int bone = 0; bone < bones.Length; bone++)
            {
                Assert.AreEqual(0, Vector3.Distance(before.AsSpan()[bone].Velocity, after.AsSpan()[bone].Velocity), 0.5f, $"bone {bone}, step {step} without strength");
                Assert.AreEqual(0, Vector3.Distance(limpBones[bone].Position, bones[bone].Position), 0.004f, $"bone {bone}, step {step} without strength");
            }
            before = after;
        }
        Assert.ThrowsExactly<ArgumentException>(() => world.Drive(body, drives.AsSpan(1)));
        drives[1] = new(Quaternion.Identity, 1.1f);
        Assert.ThrowsExactly<ArgumentException>(() => world.Drive(body, drives));
    }

    [TestMethod]
    public void ABodyHangsTheSameWhetherItIsDrivenOrHeldFirst()
    {
        (IRagdollWorld first, IRagdollWorld second) = (Create(), Create());
        RagdollStart start = new(new(0, 3, 0), Quaternion.Identity, default);
        (RagdollHandle held, RagdollHandle driven) = (first.Start(Body, start), second.Start(Body, start));
        Vector3 at = Read(first, held)[2].Position;
        JointDrive[] drives = [.. Body.Bones.Select(bone => new JointDrive(bone.RestOrientation, 1))];
        drives[3] = new(Down * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.8f), 1);
        first.Hold(held, 2, at);
        first.Drive(held, drives);
        second.Drive(driven, drives);
        second.Hold(driven, 2, at);
        float farthest = 0;
        for (int step = 0; step < 60; step++)
        {
            first.Advance(1 / 30f);
            second.Advance(1 / 30f);
            (BonePose[] one, BonePose[] other) = (Read(first, held), Read(second, driven));
            for (int bone = 0; bone < one.Length; bone++)
            {
                farthest = MathF.Max(farthest, Vector3.Distance(one[bone].Position, other[bone].Position));
            }
        }
        Assert.IsLessThan(0.0001f, farthest);
    }

    [TestMethod]
    public void AHandleOfABodyThatIsGoneIsRefusedAlsoWhereAnotherBodyTookItsPlace()
    {
        IRagdollWorld world = Create();
        RagdollHandle removed = Throw(world, Fall.Position, new(0, 0, 40));
        world.Remove(removed);
        RagdollHandle cleared = Throw(world, Fall.Position, new(0, 0, 40));
        world.Clear();
        Throw(world, Fall.Position, new(0, 0, 40));

        Assert.ThrowsExactly<ArgumentException>(() => world.IsSettled(removed));
        Assert.ThrowsExactly<ArgumentException>(() => world.IsSettled(cleared));
    }

    [TestMethod]
    public void ABodyThatIsBelowAFloorIsNotHeldByItsUnderside()
    {
        IRagdollWorld world = Create();
        RagdollHandle body = world.Start(Body, new(new(0, -3, 0), Quaternion.Identity, new(0, 12, 0)));
        float highest = float.NegativeInfinity;
        for (int step = 0; step < 90; step++)
        {
            world.Advance(Step);
            highest = Math.Max(highest, Read(world, body)[0].Position.Y);
        }

        Assert.IsGreaterThan(2, highest);
    }

    [TestMethod]
    public void WorldsThatShareTheGroundGoOnWhenAPieceIsRemovedAndRefuseToOnceItIsDisposed()
    {
        IRagdollWorld first = Create();
        BepuSolidGround ground = _grounds[0];
        IRagdollWorld second = new BepuRagdollProvider().Create(ground);
        _worlds.Add(second);
        (RagdollHandle one, RagdollHandle other) = (Throw(first, Fall.Position, new(0, 0, 40)), Throw(second, Fall.Position, new(0, 0, 40)));
        first.Advance(Step);
        second.Advance(Step);

        for (int step = 0; step < 90; step++)
        {
            // Memory that is given back is taken again at once by the pieces that come.
            ground.Remove((ulong)(step + 1));
            ground.Add((ulong)(step + 2), [new(100, 50, 100), new(100, 50, 140), new(140, 50, 140), new(140, 50, 100)], [0, 1, 2, 0, 2, 3], default, Quaternion.Identity);
            first.Advance(Step);
            second.Advance(Step);
        }

        Assert.AreSequenceEqual(Read(first, one), Read(second, other));
        Assert.IsLessThan(-5, Read(first, one)[0].Position.Y, "nothing holds it once its ground is gone");
        ground.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => first.Advance(Step));
    }

    [TestMethod]
    public void ABodyComesToRestTheSameWayWhileGroundFarAwayMoves()
    {
        (IRagdollWorld still, IRagdollWorld moving) = (Create(), Create());
        foreach (BepuSolidGround ground in _grounds)
        {
            ground.Add(2, [new(100, 0, 100), new(100, 0, 140), new(140, 0, 140), new(140, 0, 100)], [0, 1, 2, 0, 2, 3], default, Quaternion.Identity);
        }
        (RagdollHandle one, RagdollHandle other) = (Throw(still, Fall.Position, new(0, 0, 40)), Throw(moving, Fall.Position, new(0, 0, 40)));
        for (int step = 0; step < 600 && !still.IsSettled(one); step++)
        {
            _grounds[1].Move(2, new(0, step * 0.01f, 0), Quaternion.Identity);
            still.Advance(Step);
            moving.Advance(Step);
        }

        Assert.IsTrue(moving.IsSettled(other));
        Assert.AreSequenceEqual(Read(still, one), Read(moving, other));
    }

    [TestMethod]
    public void ABodyThatIsCarriedAlongWithItsGroundComesToRestOnItAsOnGroundThatStandsStill()
    {
        (IRagdollWorld still, IRagdollWorld moving) = (Create(), Create());
        (RagdollHandle one, RagdollHandle other) = (Throw(still, Fall.Position, new(0, 0, 40)), Throw(moving, Fall.Position, new(0, 0, 40)));
        Vector3 shift = new(0, 0.05f, 0.03f);
        Vector3 at = default;
        for (int step = 0; step < 600 && !(still.IsSettled(one) && moving.IsSettled(other)); step++)
        {
            still.Advance(Step);
            at += shift;
            _grounds[1].Move(1, at, Quaternion.Identity);
            moving.Carry(other, default, Quaternion.Identity, shift);
            moving.Advance(Step);
        }

        Assert.IsTrue(moving.IsSettled(other));
        foreach ((BonePose stays, BonePose rides) in Read(still, one).Zip(Read(moving, other)))
        {
            Assert.AreEqual(0, Vector3.Distance(stays.Position, rides.Position - at), 0.1f);
        }
    }

    [TestMethod]
    [DataRow(false, DisplayName = "It is taken away")]
    [DataRow(true, DisplayName = "It sinks")]
    public void ABodyThatLiesOnGroundThatGoesFallsOn(bool sinks)
    {
        IRagdollWorld world = Create();
        RagdollHandle body = Throw(world, Fall.Position, new(0, 0, 40));
        for (int step = 0; step < 600 && !world.IsSettled(body); step++)
        {
            world.Advance(Step);
        }
        Assert.IsTrue(world.IsSettled(body));
        Assert.IsTrue(sinks ? _grounds[0].Move(1, new(0, -3, 0), Quaternion.Identity) : _grounds[0].Remove(1));
        for (int step = 0; step < 60; step++)
        {
            world.Advance(Step);
        }

        float height = Read(world, body)[0].Position.Y;
        Assert.IsLessThan(-2, height);
        Assert.AreEqual(sinks, height > -3.1f, $"the ground holds it again: {height}");
    }

    // As a clip and the haste of the actor can start it, at most.
    [TestMethod]
    public void ALimbThatStartsVeryFastNeitherGoesThroughTheGroundNorThrowsTheBody()
    {
        IRagdollWorld world = Create();
        BoneMotion[] bones = RestPose(new(0, 0.95f, 0));
        bones[3] = bones[3] with { AngularVelocity = new(40, 0, 0) };
        RagdollHandle body = world.Restart(Body, new RagdollMotion(bones));
        (float highest, float lowest) = (float.NegativeInfinity, float.PositiveInfinity);
        for (int step = 0; step < 600 && !world.IsSettled(body); step++)
        {
            world.Advance(Step);
            BonePose[] poses = Read(world, body);
            highest = Math.Max(highest, poses[0].Position.Y);
            lowest = Math.Min(lowest, poses.Zip(Body.Bones).Min(static one => (one.First.Position + Vector3.Transform(new(0, one.Second.LengthMeters, 0), one.First.Orientation)).Y));
        }

        Assert.IsTrue(world.IsSettled(body), "it lies still within ten seconds");
        Assert.IsLessThan(1.1f, highest);
        Assert.IsGreaterThan(-0.05f, lowest);
    }

    [TestMethod]
    public void AJointThatStartsBeyondItsLimitsIsNotThrownBack()
    {
        IRagdollWorld world = Create();
        BoneMotion[] bones = RestPose(new(0, 1.5f, 0));
        Quaternion swing = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1.8f);
        bones[2] = bones[2] with { Orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -2.4f) };
        bones[3] = bones[3] with { Orientation = swing * Down * Quaternion.CreateFromAxisAngle(Vector3.UnitY, 2) };
        RagdollHandle body = world.Restart(Body, new RagdollMotion(bones));
        for (int step = 1; step <= 10; step++)
        {
            world.Advance(Step);
            world.ReadMotion(body, out RagdollMotion motion);
            foreach (BoneMotion bone in motion.AsSpan())
            {
                Assert.IsLessThan((9.81f * step * Step) + 0.1f, bone.Velocity.Length(), $"step {step}");
                Assert.IsLessThan(0.5f, bone.AngularVelocity.Length(), $"step {step}");
            }
        }
        for (int step = 0; step < 600 && !world.IsSettled(body); step++)
        {
            world.Advance(Step);
        }

        Assert.IsTrue(world.IsSettled(body), "it lies still within ten seconds");
    }

    // Thigh, calf: the leg hangs down, and its knee bends to -Z.
    private static readonly RagdollSkeleton Leg = new(
        [
            new(-1, 0.12f, 0.3f, Vector3.Zero, Quaternion.Identity, 3, 0, 0, 0),
            new(0, 0.07f, 0.4f, Vector3.Zero, Down, 1.5f, 1, -0.2f, 0.2f),
            new(1, 0.06f, 0.4f, new(0, 0.4f, 0), Quaternion.Identity, 1, 0.1f, 0, 0, -Vector3.UnitX, 0, 2.3f),
        ],
        70);

    [TestMethod]
    public void AKneeIsBentOneWayOnlyFromWhicheverSideTheBodyIsPushed()
    {
        float most = 0;
        for (int push = 0; push < 16; push++)
        {
            IRagdollWorld world = Create();
            RagdollHandle body = world.Start(Leg, new(new(0, 1, 0), Quaternion.Identity, default));
            world.Push(body, Vector3.Transform(new Vector3(0, 0, 40), Quaternion.CreateFromAxisAngle(Vector3.UnitY, push * MathF.Tau / 16)), new(0, 0.1f, 0));
            Vector3 along = default;
            float bend = 0;
            for (int step = 0; step < 300; step++)
            {
                world.Advance(1 / 30f);
                BonePose[] bones = new BonePose[Leg.Bones.Length];
                world.ReadPose(body, bones);
                along = Vector3.Transform(Vector3.UnitY, Quaternion.Conjugate(bones[1].Orientation) * bones[2].Orientation);
                bend = MathF.Atan2(-along.Z, along.Y);
                most = MathF.Max(most, bend);
            }
            Assert.AreEqual(0, along.X, 0.15f, $"push {push}, to the side");
            Assert.IsTrue(bend is > -0.1f and < 2.4f, $"push {push}: {bend}");
        }
        Assert.IsGreaterThan(0.5f, most);
    }

    [TestMethod]
    public void AKneeThatStartsBentTheWrongWayIsNotThrownBack()
    {
        IRagdollWorld world = Create();
        Quaternion wrong = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.2f) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.17f);
        RagdollHandle body = world.Restart(Leg, new RagdollMotion(
            [new(new(0, 2, 0), Quaternion.Identity, default, default), new(new(0, 2, 0), Down, default, default), new(new(0, 1.6f, 0), wrong * Down, default, default)]));
        for (int step = 0; step < 10; step++)
        {
            world.Advance(Step);
            world.ReadMotion(body, out RagdollMotion motion);
            Assert.IsLessThan(0.05f, motion.AsSpan()[2].AngularVelocity.Length(), $"step {step}");
        }
    }

    // As far as all machines agree.
    [TestMethod]
    public void ABodyWhoseJointsSwingToAllSidesFallsAsItDidBeforeOthersBentOneWay()
    {
        IRagdollWorld world = Create();
        RagdollHandle body = Throw(world, Fall.Position, new(0, 0, 40));
        for (int step = 0; step < 40; step++)
        {
            world.Advance(Step);
        }
        Vector3[] expected =
        [
            new(0.62178445f, 0.6242315f, 0.72442245f), new(0.6596584f, 0.80717146f, 0.89065593f), new(0.7277142f, 1.2649959f, 1.1878654f), new(0.7203153f, 0.60779774f, 0.71995974f),
            new(0.5232271f, 0.6405554f, 0.7288035f),
        ];
        foreach ((Vector3 before, BonePose now) in expected.Zip(Read(world, body)))
        {
            Assert.AreEqual(0, Vector3.Distance(before, now.Position), 1e-3f);
        }
    }

    private static BoneMotion[] RestPose(Vector3 root)
    {
        BoneMotion[] bones = new BoneMotion[Body.Bones.Length];
        for (int index = 0; index < bones.Length; index++)
        {
            RagdollBone bone = Body.Bones[index];
            Vector3 parent = bone.Parent < 0 ? root : bones[bone.Parent].Position;
            bones[index] = new(parent + bone.RestPosition, bone.RestOrientation, default, default);
        }
        return bones;
    }

    private static RagdollHandle Throw(IRagdollWorld world, Vector3 at, Vector3 push)
    {
        RagdollHandle body = world.Start(Body, Fall with { Position = at });
        world.Push(body, push, at + new Vector3(0, 0.4f, 0));
        return body;
    }

    private static BonePose[] Read(IRagdollWorld world, RagdollHandle body)
    {
        BonePose[] poses = new BonePose[Body.Bones.Length];
        world.ReadPose(body, poses);
        return poses;
    }

    // A floor, and a wall at x = 2 that faces the body.
    private BepuSolidGround CreateWalled()
    {
        const float Size = 0.25f;
        List<Vector3> vertices = [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)];
        List<int> triangles = [0, 1, 2, 0, 2, 3];
        for (float z = -2; z < 6; z += Size)
        {
            for (float y = 0; y < 3; y += Size)
            {
                int first = vertices.Count;
                vertices.AddRange([new(2, y, z), new(2, y, z + Size), new(2, y + Size, z + Size), new(2, y + Size, z)]);
                triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
            }
        }
        BepuSolidGround ground = new();
        ground.Add(1, [.. vertices], [.. triangles], default, Quaternion.Identity);
        _grounds.Add(ground);
        return ground;
    }

    private IRagdollWorld Create()
    {
        BepuSolidGround ground = new();
        ground.Add(1, [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)], [0, 1, 2, 0, 2, 3], default, Quaternion.Identity);
        _grounds.Add(ground);
        IRagdollWorld world = new BepuRagdollProvider().Create(ground);
        _worlds.Add(world);
        return world;
    }
}
