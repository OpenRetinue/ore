// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Physics.Ragdolls;
using Ore.Simulation.Ragdolls;

namespace Ore.Godot.Tests;

[TestClass]
public sealed partial class LimpBonesTests : IDisposable
{
    private const int Hips = 0, Arm = 1, Finger = 2;

    private static readonly BonePose[] Standing = [new(new(0, 1, 0), System.Numerics.Quaternion.Identity), new(new(0, 1.5f, 0), System.Numerics.Quaternion.Identity)];

    private readonly Node3D _body = new();
    private readonly Skeleton3D _skeleton = new();
    private readonly Transform3D[] _drawn = new Transform3D[3];

    public LimpBonesTests()
    {
        foreach ((string name, Vector3 rest) in new[] { ("hips", new Vector3(0, 1, 0)), ("arm", new Vector3(0, 0.5f, 0)), ("finger", new Vector3(0, 0.2f, 0)) })
        {
            int bone = _skeleton.AddBone(name);
            _skeleton.SetBoneParent(bone, bone - 1);
            _skeleton.SetBoneRest(bone, new Transform3D(Basis.Identity, rest));
        }
        _skeleton.ResetBonePoses();
        _skeleton.SkeletonUpdated += () =>
        {
            for (int bone = 0; bone < _drawn.Length; bone++)
            {
                _drawn[bone] = _skeleton.GetBoneGlobalPose(bone);
            }
        };
        _body.AddChild(_skeleton);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(_body);
    }

    public void Dispose() => _body.Free();

    [GodotTestMethod]
    public void ALimbKeepsItsLengthOnTheWayIntoAFallAndOutOfItAndTheBonesAreFoundWhereTheyAreDrawn()
    {
        LimpBones limp = new(_skeleton, Define("arm"), _body);
        // The clip bends the finger, which the world does not know.
        _skeleton.SetBonePoseRotation(Finger, new Quaternion(Vector3.Right, 0.5f));
        limp.TryShow(Hang(1), isBlended: true);

        Advance(0.06);
        AssertDrawn(turn: 1);
        Advance(0.07);
        AssertDrawn(turn: 2);
        Assert.IsTrue(_skeleton.GetBoneGlobalPose(Hips).Origin.IsEqualApprox(new Vector3(0, 1, 0)), "The pose of the clip stays as it is.");

        limp.Stop(isBlended: true);
        Advance(0.4);
        AssertDrawn(turn: 1);
        limp.TryShow(Hang(1), isBlended: true);
        Advance(0);
        AssertDrawn(turn: 1);
        limp.Stop(isBlended: true);
        Assert.IsTrue(limp.IsShown);
        Advance(0.9);
        Assert.IsFalse(limp.IsShown);
        AssertDrawn(turn: 0);

        void AssertDrawn(float turn)
        {
            Assert.AreEqual(0.5f, _drawn[Hips].Origin.DistanceTo(_drawn[Arm].Origin), 1e-4f);
            Assert.AreEqual(0, _drawn[Arm].Basis.GetRotationQuaternion().AngleTo(new Quaternion(Vector3.Back, turn)), 1e-2f);
            Assert.AreEqual(0.5f, (_drawn[Arm].Basis.Inverse() * _drawn[Finger].Basis).GetRotationQuaternion().GetAngle(), 1e-3f);
            for (int bone = 0; bone < _drawn.Length; bone++)
            {
                Assert.IsTrue(limp.FindGlobalPose(bone).IsEqualApprox(_drawn[bone]), $"{_skeleton.GetBoneName(bone)}: {limp.FindGlobalPose(bone)}, drawn {_drawn[bone]}");
            }
        }
    }

    [GodotTestMethod]
    public void ABodyFallsFromWhereTheModifiersOfTheGameDrewItAlsoOnItsWayOutOfAFall()
    {
        LimpBones limp = new(_skeleton, Define("arm"), _body);
        limp.TryShow(Hang(1), isBlended: false);
        limp.Stop(isBlended: true);
        Lowering lowering = new();
        _skeleton.AddChild(lowering);
        Advance(0.4);
        AssertFallsFromTheDrawnPose();

        limp.Stop(isBlended: true);
        Advance(1);
        lowering.Active = true;
        Advance(0.01);
        Assert.IsTrue(_drawn[Hips].Origin.IsEqualApprox(new Vector3(0, 0.6f, 0)), $"{_drawn[Hips]}");
        AssertFallsFromTheDrawnPose();
        Advance(1);
        Assert.IsTrue(_drawn[Hips].Origin.IsEqualApprox(new Vector3(0, 1, 0)), $"{_drawn[Hips]}");

        void AssertFallsFromTheDrawnPose()
        {
            Transform3D[] before = [.. _drawn];
            limp.TryShow(Hang(1), isBlended: true);
            lowering.Active = false;
            Advance(0);
            for (int bone = 0; bone < _drawn.Length; bone++)
            {
                Assert.IsTrue(_drawn[bone].IsEqualApprox(before[bone]), $"{_skeleton.GetBoneName(bone)}: {_drawn[bone]}, before {before[bone]}");
            }
        }
    }

    [GodotTestMethod]
    public void ABodyThatFallsAgainInTheFrameInWhichItStoodUpIsDrawnOnce()
    {
        LimpBones limp = new(_skeleton, Define("arm"), _body);
        limp.TryShow(Hang(1), isBlended: true);
        limp.Stop(isBlended: false);
        limp.TryShow(Hang(1), isBlended: true);

        Advance(0.06);

        // Halfway to where it hangs.
        Assert.AreEqual(1, _drawn[Arm].Basis.GetRotationQuaternion().AngleTo(Quaternion.Identity), 1e-2f);
    }

    [GodotTestMethod]
    public void AFrameOfABodyThatFallsOrStandsUpAllocatesNothing()
    {
        LimpBones limp = new(_skeleton, Define("arm"), _body);
        BonePose[] hanging = Hang(1);
        limp.TryShow(Standing, isBlended: true);
        limp.TryShow(hanging, isBlended: true);
        Frame();
        limp.Stop(isBlended: true);
        Frame();
        limp.TryShow(Standing, isBlended: true);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 10; frame++)
        {
            limp.TryShow(frame % 2 == 0 ? hanging : Standing, isBlended: true);
            Frame();
        }
        long limpBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        limp.Stop(isBlended: true);
        before = GC.GetAllocatedBytesForCurrentThread();
        for (int frame = 0; frame < 10; frame++)
        {
            Frame();
        }

        Assert.AreEqual((0L, 0L), (limpBytes, GC.GetAllocatedBytesForCurrentThread() - before));

        void Frame()
        {
            limp.DrawOver(0.01f);
            limp.FindGlobalPose(Finger);
        }
    }

    [GodotTestMethod]
    public void ASkeletonThatLacksABoneIsDrawnAsItsClipsHaveIt()
    {
        LimpBones limp = new(_skeleton, Define("tail"), _body);

        Assert.IsFalse(limp.TryShow(Hang(1), isBlended: true));
        Assert.IsFalse(limp.IsShown);
        Assert.IsTrue(limp.FindGlobalPose(Arm).Origin.IsEqualApprox(new Vector3(0, 1.5f, 0)));
    }

    // Both bones are turned by as much around where they begin, so that the arm goes round the hips.
    private static BonePose[] Hang(float turn)
    {
        System.Numerics.Quaternion hips = System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitZ, turn);
        return [new(new(0, 1, 0), hips), new(new System.Numerics.Vector3(0, 1, 0) + System.Numerics.Vector3.Transform(new(0, 0.5f, 0), hips), hips * hips)];
    }

    private void Advance(double seconds)
    {
        _skeleton.Advance(seconds);
        _skeleton.Notification((int)Skeleton3D.NotificationUpdateSkeleton);
    }

    private static SkeletonDefinition Define(string second) => new()
    {
        Id = new("man"),
        MassKilograms = 70,
        Bones =
        [
            new() { Name = "hips", RadiusMeters = 0.1f, LengthMeters = 0.5f, RestPosition = new(0, 1, 0) },
            new() { Name = second, Parent = "hips", RadiusMeters = 0.1f, LengthMeters = 0.2f, RestPosition = new(0, 0.5f, 0) },
        ],
    };

    private sealed partial class Lowering : SkeletonModifier3D
    {
        public override void _ProcessModificationWithDelta(double delta)
        {
            Skeleton3D skeleton = GetSkeleton();
            skeleton.SetBonePosePosition(Hips, skeleton.GetBonePosePosition(Hips) + new Vector3(0, -0.4f, 0));
            skeleton.SetBonePoseRotation(Arm, skeleton.GetBonePoseRotation(Arm) * new Quaternion(Vector3.Right, 0.5f));
        }
    }
}
