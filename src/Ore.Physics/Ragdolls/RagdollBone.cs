// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics.Ragdolls;

/// <summary>A bone of a <see cref="RagdollSkeleton"/>: a capsule from its origin along its own Y axis, and the joint to its parent.
/// </summary>
/// <param name="Parent">The index of the parent bone, which comes before it, or -1 for the root.</param>
/// <param name="RadiusMeters">The radius of the capsule.</param>
/// <param name="LengthMeters">The length between the centres of the round ends.</param>
/// <param name="RestPosition">Where the origin is in rest pose, relative to the parent, or in the body for the root.</param>
/// <param name="RestOrientation">How the bone is turned in rest pose, relative to the parent, or in the body for the root.</param>
/// <param name="MassShare">Its share of the mass of the body. The shares need not add up to 1.</param>
/// <param name="SwingRadians">How far the bone may swing away from its rest direction, or, with <paramref name="BendAxis"/>, how far it gives to the sides of its bend and
/// twists. Not used for the root.</param>
/// <param name="TwistLeastRadians">How far it may twist about its own axis in one direction, as a negative angle.</param>
/// <param name="TwistMostRadians">How far it may twist in the other direction.</param>
/// <param name="BendAxis">The axis of length 1, in the frame of the bone, about which a joint such as a knee bends, or null for one that swings to all sides. With it the limits of twist are 0.</param>
/// <param name="BendLeastRadians">How far it may bend about the axis in one direction, as a negative angle.</param>
/// <param name="BendMostRadians">How far it may bend in the other direction.</param>
public readonly record struct RagdollBone(
    int Parent,
    float RadiusMeters,
    float LengthMeters,
    Vector3 RestPosition,
    Quaternion RestOrientation,
    float MassShare,
    float SwingRadians,
    float TwistLeastRadians,
    float TwistMostRadians,
    Vector3? BendAxis = null,
    float BendLeastRadians = 0,
    float BendMostRadians = 0);
