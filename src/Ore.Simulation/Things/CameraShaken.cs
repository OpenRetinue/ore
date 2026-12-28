// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>Content or a rule has asked for the camera to shake, for whatever shows the world.</summary>
/// <param name="At">Who or what it comes from, or the entity of the world for nobody.</param>
/// <param name="Point">Where it comes from. Without it, it is felt everywhere alike.</param>
/// <param name="Strength">By how many degrees the camera turns to each side at most.</param>
/// <param name="Seconds">How long it lasts.</param>
/// <param name="Reach">How far from <paramref name="Point"/> it is felt, in metres, weaker with the distance. Without it, it is felt at any distance alike.</param>
public readonly record struct CameraShaken(EntityId At, Vector3? Point, float Strength, float Seconds, float? Reach = null)
{
    /// <summary>By how many metres the camera moves to each side at most, along each of the <see cref="Axes"/>.</summary>
    public Vector3 Move { get; init; }

    /// <summary>Along whose axes <see cref="Move"/> is, those of the picture or of the world.</summary>
    public ShakeAxes Axes { get; init; }

    /// <summary>How often it swells and dies away, each time weaker than before. Without it, it is strongest at once and fades.</summary>
    public int? Swells { get; init; }

    /// <summary>Up to how far from <see cref="Point"/> it is felt in full, in metres. From there it fades evenly to nothing at <see cref="Reach"/>.</summary>
    public float InnerReach { get; init; }

    /// <summary>From where the distance is measured. Without it, that is up to whatever shows the world.</summary>
    public ShakeDistance? MeasuredFrom { get; init; }
}
