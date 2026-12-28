// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Ragdolls;

/// <summary>A bone of a <see cref="SkeletonDefinition"/>: a capsule from its origin along its own Y axis, and the joint to its parent.</summary>
public sealed record SkeletonBone
{
    /// <summary>The name of the bone in the model, which the host shows it with.</summary>
    public required string Name { get; init; }

    /// <summary>The name of the bone that it hangs from, which comes before it, or null for the first.</summary>
    public string? Parent { get; init; }

    /// <summary>The radius of the capsule.</summary>
    public required float RadiusMeters { get; init; }

    /// <summary>The length between the centres of the round ends.</summary>
    public required float LengthMeters { get; init; }

    /// <summary>Where its origin is in rest pose, from that of the parent, or from the place of the body for the first.</summary>
    public Vector3 RestPosition { get; init; }

    /// <summary>How it is turned in rest pose, from the parent, or from the facing of the body for the first.</summary>
    public Quaternion RestOrientation { get; init; } = Quaternion.Identity;

    /// <summary>Its share of the mass of the body. The shares need not add up to 1.</summary>
    public float MassShare { get; init; } = 1;

    /// <summary>How far it may swing away from its rest direction, or, with <see cref="BendAxis"/>, how far it gives to the sides of its bend and twists.</summary>
    public float SwingRadians { get; init; }

    /// <summary>How far it may twist about its own axis in one direction, as a negative angle.</summary>
    public float TwistLeastRadians { get; init; }

    /// <summary>How far it may twist in the other direction.</summary>
    public float TwistMostRadians { get; init; }

    /// <summary>The axis of length 1, in the frame of the bone, about which a joint such as a knee bends, or null for one that swings to all sides.</summary>
    public Vector3? BendAxis { get; init; }

    /// <summary>How far it may bend about <see cref="BendAxis"/> in one direction, as a negative angle.</summary>
    public float BendLeastRadians { get; init; }

    /// <summary>How far it may bend in the other direction.</summary>
    public float BendMostRadians { get; init; }
}
