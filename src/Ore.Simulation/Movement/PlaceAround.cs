// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Movement;

/// <summary>Where somebody stands around somebody else, such as an attacker around a target. It goes along with whoever is in the
/// middle and does not turn with them. While a platform carries both, a claim on it turns with the platform. Everything is measured in
/// the plane, so the game checks the height itself.</summary>
/// <param name="Direction">From the middle, an angle as in <see cref="Turning"/>.</param>
/// <param name="Distance">From the middle to whoever stands there, in metres.</param>
/// <param name="Radius">How much room they get to each side, in metres. With 3 cm more than their own radius they can still
/// walk in between two others.</param>
public readonly record struct PlaceAround(float Direction, float Distance, float Radius)
{
    // In metres. Places that touch may stand side by side in spite of rounding.
    private const float Tolerance = 1e-3f;

    /// <summary>Whether whoever claims it stands there already. It then fits beside each other place, also one that it overlaps and to which
    /// somebody is still on the way.</summary>
    public bool StandsThere { get; init; }

    /// <summary>The place at a distance that is nearest to where somebody is now.</summary>
    public static PlaceAround Toward(Vector3 middle, Vector3 position, float distance, float radius) =>
        new(MathF.Atan2(position.X - middle.X, position.Z - middle.Z), distance, radius);

    /// <summary>Where it is when the middle is there, at the same height. Around somebody who may jump, the middle is
    /// <see cref="WorldView.GetPlaceOnGround"/>.</summary>
    public Vector3 GetPosition(Vector3 middle)
    {
        (float sin, float cos) = MathF.SinCos(Direction);
        return middle + (new Vector3(sin, 0, cos) * Distance);
    }

    internal bool IsValid => float.IsFinite(Direction) && Distance > 0 && float.IsFinite(Distance) && Radius >= 0 && float.IsFinite(Radius);

    internal bool Overlaps(PlaceAround other) =>
        Vector3.Distance(GetPosition(Vector3.Zero), other.GetPosition(Vector3.Zero)) < Radius + other.Radius - Tolerance;

    internal PlaceAround Turned(float radians) => this with { Direction = Turning.Normalize(Direction + radians) };

    /// <summary>How far apart the directions of two places are that touch, or null if they have room in any direction or in none.
    /// </summary>
    internal float? GetAngleTo(PlaceAround other)
    {
        float apart = Radius + other.Radius;
        float cos = ((Distance * Distance) + (other.Distance * other.Distance) - (apart * apart)) / (2 * Distance * other.Distance);
        return cos is >= -1 and <= 1 ? MathF.Acos(cos) : null;
    }
}
