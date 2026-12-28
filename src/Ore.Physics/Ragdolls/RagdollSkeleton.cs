// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using System.Numerics;

namespace Ore.Physics.Ragdolls;

/// <summary>The bones of a body that falls, made once for a kind of body and shared by all of that kind.</summary>
public sealed class RagdollSkeleton
{
    /// <summary>The most that a body may weigh, in kilograms.</summary>
    public const float MostMassKilograms = 100_000;

    /// <summary>The most that the radius or the length of a bone may be, in metres.</summary>
    public const float MostSizeMeters = 100;

    /// <summary>The least share of the mass that a bone may have. A share is weighed against those of the other bones.</summary>
    public const float LeastMassShare = 0.001f;

    /// <summary>The most share of the mass that a bone may have.</summary>
    public const float MostMassShare = 1000;

    /// <summary>Makes a skeleton and checks it.</summary>
    /// <param name="bones">The bones, each after its parent.</param>
    /// <param name="massKilograms">The mass of the whole body, in kilograms.</param>
    /// <exception cref="ArgumentOutOfRangeException">The mass is not more than 0 and at most <see cref="MostMassKilograms"/>.</exception>
    /// <exception cref="ArgumentException">There is no bone or more than <see cref="RagdollMotion.MostBones"/>, the first bone is not
    /// the only root, a parent comes after its child, or a size, a share, a limit or a rest value is not valid.</exception>
    public RagdollSkeleton(ImmutableArray<RagdollBone> bones, float massKilograms)
    {
        if (bones.IsDefaultOrEmpty || bones.Length > RagdollMotion.MostBones)
        {
            throw new ArgumentException($"A skeleton has from 1 to {RagdollMotion.MostBones} bones.", nameof(bones));
        }
        if (!(massKilograms is > 0 and <= MostMassKilograms))
        {
            throw new ArgumentOutOfRangeException(nameof(massKilograms), massKilograms, $"The mass is more than 0 and at most {MostMassKilograms} kg.");
        }
        for (int index = 0; index < bones.Length; index++)
        {
            if (FindFault(bones[index], index) is { } fault)
            {
                throw new ArgumentException($"Bone {index}: {fault}", nameof(bones));
            }
        }
        Bones = bones;
        MassKilograms = massKilograms;
    }

    /// <summary>The bones, each after its parent. The first is the root.</summary>
    public ImmutableArray<RagdollBone> Bones { get; }

    /// <summary>The mass of the whole body, in kilograms.</summary>
    public float MassKilograms { get; }

    /// <summary>Reads where each bone is in rest pose, in the frame of the body.</summary>
    /// <param name="poses">Gets a pose for each bone. It is at least as long as there are bones.</param>
    /// <exception cref="ArgumentException">The span is too short.</exception>
    public void ReadRest(Span<BonePose> poses)
    {
        if (poses.Length < Bones.Length)
        {
            throw new ArgumentException($"The body has {Bones.Length} bones.", nameof(poses));
        }
        for (int index = 0; index < Bones.Length; index++)
        {
            RagdollBone bone = Bones[index];
            poses[index] = bone.Parent < 0
                ? new(bone.RestPosition, bone.RestOrientation)
                : new(
                    poses[bone.Parent].Position + Vector3.Transform(bone.RestPosition, poses[bone.Parent].Orientation),
                    Quaternion.Normalize(poses[bone.Parent].Orientation * bone.RestOrientation));
        }
    }

    private static string? FindFault(in RagdollBone bone, int index) =>
        (index == 0 ? bone.Parent != -1 : bone.Parent < 0) ? "only the first bone is the root."
        : bone.Parent >= index ? "its parent comes after it."
        : !(bone.RadiusMeters is > 0 and <= MostSizeMeters) || !(bone.LengthMeters is >= 0 and <= MostSizeMeters)
            ? $"its capsule is not more than 0 and at most {MostSizeMeters} m wide, and at most {MostSizeMeters} m long."
        : !(bone.MassShare is >= LeastMassShare and <= MostMassShare) ? $"its share of the mass is not from {LeastMassShare} to {MostMassShare}."
        : !IsFinite(bone.RestPosition) || !IsFinite(bone.RestOrientation) || MathF.Abs(bone.RestOrientation.LengthSquared() - 1) > 0.01f
            ? "its rest position is not finite, or its rest orientation is not of length 1."
        : !(bone.SwingRadians is >= 0 and <= MathF.PI) || !(bone.TwistLeastRadians is <= 0 and >= -MathF.PI)
            || !(bone.TwistMostRadians is >= 0 and <= MathF.PI) || !(bone.BendLeastRadians is <= 0 and >= -MathF.PI)
            || !(bone.BendMostRadians is >= 0 and <= MathF.PI) ? "a limit of its joint is outside 0 to pi."
        : bone.BendAxis is { } axis && !(MathF.Abs(axis.LengthSquared() - 1) <= 0.01f) ? "the axis of its bend is not of length 1."
        : bone.BendAxis is not null && (bone.TwistLeastRadians, bone.TwistMostRadians) != (0, 0) ? "a joint with an axis of its bend has no limits of twist."
        : bone.BendAxis is null && (bone.BendLeastRadians, bone.BendMostRadians) != (0, 0) ? "a joint with limits of its bend has an axis for it."
        : null;

    private static bool IsFinite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static bool IsFinite(Quaternion value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);
}
