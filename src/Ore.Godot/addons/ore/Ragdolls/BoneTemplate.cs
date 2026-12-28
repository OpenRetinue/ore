// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using Godot;

namespace Ore.Godot;

/// <summary>What <see cref="SkeletonWriter"/> makes of a bone of the model: where it hangs and how it is shaped, for a body of the reference height.</summary>
/// <param name="Name">The name of the bone in the model.</param>
/// <param name="Parent">The name of the bone that it hangs from, or null for the root. It comes before the bone.</param>
/// <param name="Tip">The name of the bone where its capsule ends, or null to give it <paramref name="LengthMeters"/>.</param>
/// <param name="RadiusMeters">The radius of the capsule.</param>
/// <param name="MassShare">Its share of the mass of the body. The shares need not add up to 1.</param>
/// <param name="SwingRadians">How far it may swing away from its rest direction, or, with <paramref name="BendsTowards"/>, how far it gives to the sides of its bend and twists.</param>
/// <param name="TwistRadians">How far it may twist about its axis to either side, which is 0 with <paramref name="BendsTowards"/>.</param>
/// <param name="LengthMeters">The length of the capsule where there is no tip.</param>
/// <param name="BendsTowards">For a joint that bends one way: where the end of the bone goes from its rest pose as it bends, in the frame of the body, which looks along +Z. A knee bends to the
/// back, an elbow to the front.</param>
/// <param name="BendRadians">How far such a joint bends from where the bone goes on straight from its parent.</param>
public sealed record BoneTemplate(
    string Name,
    string? Parent,
    string? Tip,
    float RadiusMeters,
    float MassShare,
    float SwingRadians,
    float TwistRadians,
    float LengthMeters = 0,
    Vector3? BendsTowards = null,
    float BendRadians = 0);
