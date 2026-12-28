// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;
using Ore.Presentation.Bodies;

namespace Ore.Godot;

/// <summary>Bends the arms of a model to what the hands reach for, from the pose that the clip and the gaze give in each frame.</summary>
internal sealed class BodyReach
{
    private readonly Skeleton3D _skeleton;
    private readonly Transform3D _bodyFromSkeleton;
    private readonly Quaternion _turnOfSkeleton;
    private readonly Arm? _left;
    private readonly Arm? _right;

    private BodyReach(Skeleton3D skeleton, in Transform3D bodyFromSkeleton, Arm? left, Arm? right)
    {
        (_skeleton, _bodyFromSkeleton, _left, _right) = (skeleton, bodyFromSkeleton, left, right);
        _turnOfSkeleton = bodyFromSkeleton.Basis.GetRotationQuaternion();
    }

    /// <summary>Whether both arms are as in the clip.</summary>
    public bool IsOver => _left is not { IsAtWork: true } && _right is not { IsAtWork: true };

    /// <summary>Finds the bones in a skeleton.</summary>
    /// <param name="definition">The arms.</param>
    /// <param name="skeleton">Of the model.</param>
    /// <param name="bodyFromSkeleton">Where the skeleton is in the body.</param>
    /// <param name="fault">Gets what is wrong with a bone, or null.</param>
    public static BodyReach? TryCreate(ArmsDefinition definition, Skeleton3D skeleton, in Transform3D bodyFromSkeleton, out string? fault)
    {
        fault = null;
        Arm? left = FindArm(BodySide.Left, definition.Left, skeleton, bodyFromSkeleton, ref fault);
        Arm? right = FindArm(BodySide.Right, definition.Right, skeleton, bodyFromSkeleton, ref fault);
        return fault is null ? new BodyReach(skeleton, bodyFromSkeleton, left, right) : null;
    }

    /// <summary>Begins anew with the arms as in the clip: see <see cref="ReachMotion.Reset"/>.</summary>
    public void Reset(bool cuts)
    {
        _left?.Reset(cuts);
        _right?.Reset(cuts);
    }

    /// <summary>Says to what a hand reaches, in world space, or null to let go.</summary>
    public void Tell(BodySide side, in ReachPoint? target)
    {
        if (Of(side) is { } arm)
        {
            arm.Target = target;
        }
    }

    /// <summary>Whether a bone is one of an arm or hangs on it.</summary>
    public bool IsOnArm(BodySide side, int bone) => Of(side) is { } arm && (bone == arm.Upper || _skeleton.IsBelow(bone, arm.Upper));

    /// <summary>Bends the arms for one frame. It belongs into a modifier of the skeleton, which gives the pose of the clip back afterwards.</summary>
    public void Turn(float seconds)
    {
        Turn(_left, seconds);
        Turn(_right, seconds);
    }

    /// <summary>Names the bones that it turns. A clip that goes on may move an arm at once, and the hand is still where it reaches.</summary>
    public void AddTo(TurnedBones turned)
    {
        Add(_left);
        Add(_right);

        void Add(Arm? arm)
        {
            if (arm is { IsAtWork: true })
            {
                turned.Add(arm.Upper, stays: true);
                turned.Add(arm.Lower, stays: true);
                turned.Add(arm.Hand, stays: true);
            }
        }
    }

    private Arm? Of(BodySide side) => side == BodySide.Left ? _left : _right;

    private static Arm? FindArm(BodySide side, ArmBones? bones, Skeleton3D skeleton, in Transform3D bodyFromSkeleton, ref string? fault)
    {
        if (bones is null || fault is not null)
        {
            return null;
        }
        (int upper, int lower, int hand) = (skeleton.FindBone(bones.Upper), skeleton.FindBone(bones.Lower), skeleton.FindBone(bones.Hand));
        if (upper < 0 || lower < 0 || hand < 0)
        {
            fault = $"has no bone '{(upper < 0 ? bones.Upper : lower < 0 ? bones.Lower : bones.Hand)}'";
            return null;
        }
        if (!skeleton.IsBelow(lower, upper) || !skeleton.IsBelow(hand, lower))
        {
            fault = $"has the bones '{bones.Upper}', '{bones.Lower}' and '{bones.Hand}' not each below the one before it";
            return null;
        }
        ArmPose rest = Read(bodyFromSkeleton, skeleton.GetBoneGlobalRest(upper), skeleton.GetBoneGlobalRest(lower), skeleton.GetBoneGlobalRest(hand));
        if (!ReachMotion.Fits(rest))
        {
            fault = $"has the arm of '{bones.Upper}' neither hanging nor spread in its rest pose";
            return null;
        }
        Vector3 fingers = Vector3.Zero;
        int count = 0;
        foreach (int child in skeleton.GetBoneChildren(hand))
        {
            Vector3 away = skeleton.GetBoneRest(child).Origin;
            if (away.LengthSquared() > 1e-8f)
            {
                fingers += away;
                count++;
            }
        }
        System.Numerics.Vector3? knuckles = count == 0 ? null : (bodyFromSkeleton * (skeleton.GetBoneGlobalRest(hand) * (fingers / count))).ToNumerics();
        return new Arm(upper, lower, hand, new ReachMotion(side, rest, knuckles));
    }

    private void Turn(Arm? arm, float seconds)
    {
        if (arm is not { IsAtWork: true })
        {
            return;
        }
        Transform3D upper = _skeleton.GetBoneGlobalPose(arm.Upper);
        Transform3D lower = _skeleton.GetBoneGlobalPose(arm.Lower);
        Transform3D hand = _skeleton.GetBoneGlobalPose(arm.Hand);
        ReachPoint target = arm.Target ?? default;
        System.Numerics.Vector3? goal = arm.Target is null ? null : (_bodyFromSkeleton * (_skeleton.GetGlobalTransformInterpolated().AffineInverse() * target.At)).ToNumerics();
        (System.Numerics.Quaternion ofUpper, System.Numerics.Quaternion ofLower, System.Numerics.Quaternion ofHand) =
            arm.Motion.Step(seconds, Read(_bodyFromSkeleton, upper, lower, hand), goal, target.Distance, target.TurnsPalm);
        Quaternion above = Turn(arm.Upper, ofUpper, upper, Quaternion.Identity);
        above = Turn(arm.Lower, ofLower, lower, above);
        Turn(arm.Hand, ofHand, hand, above);
    }

    // Turns a bone that hangs on one which has turned in this frame, and gives how far it has turned itself. It asks the skeleton for no pose, since that would work it out anew after each turn.
    private Quaternion Turn(int bone, System.Numerics.Quaternion inBody, in Transform3D pose, Quaternion above)
    {
        Quaternion before = pose.Basis.GetRotationQuaternion();
        Quaternion wanted = _turnOfSkeleton.Inverse() * inBody.ToGodot();
        Quaternion own = before.Inverse() * above.Inverse() * wanted;
        _skeleton.SetBonePoseRotation(bone, (_skeleton.GetBonePoseRotation(bone) * own).Normalized());
        return (wanted * before.Inverse()).Normalized();
    }

    private static ArmPose Read(in Transform3D bodyFromSkeleton, in Transform3D upper, in Transform3D lower, in Transform3D hand)
    {
        Quaternion turn = bodyFromSkeleton.Basis.GetRotationQuaternion();
        return new((bodyFromSkeleton * upper.Origin).ToNumerics(), (bodyFromSkeleton * lower.Origin).ToNumerics(), (bodyFromSkeleton * hand.Origin).ToNumerics(),
            (turn * upper.Basis.GetRotationQuaternion()).Normalized().ToNumerics(), (turn * lower.Basis.GetRotationQuaternion()).Normalized().ToNumerics(), (turn * hand.Basis.GetRotationQuaternion()).Normalized().ToNumerics());
    }

    private sealed class Arm(int upper, int lower, int hand, ReachMotion motion)
    {
        public int Upper => upper;

        public int Lower => lower;

        public int Hand => hand;

        public ReachMotion Motion => motion;

        public ReachPoint? Target { get; set; }

        public bool IsAtWork => Target is not null || !motion.IsOver;

        public void Reset(bool cuts) => motion.Reset(cuts);
    }
}

/// <summary>A place to which a hand reaches.</summary>
/// <param name="At">Where it is, in world space.</param>
/// <param name="Distance">How many metres the palm stays away from it.</param>
/// <param name="TurnsPalm">Whether the palm turns to it.</param>
internal readonly record struct ReachPoint(Vector3 At, float Distance, bool TurnsPalm);
