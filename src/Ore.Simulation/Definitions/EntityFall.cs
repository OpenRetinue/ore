// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
using System.Numerics;
using Ore.Simulation.Projectiles;

namespace Ore.Simulation.Definitions;

/// <summary>As what box something falls and bounces that a scene drops, such as a sword.</summary>
/// <param name="Size">The full length along each axis of its model, in metres, each above 0.</param>
public sealed record EntityFall(Vector3 Size)
{
    /// <summary>The full length along each axis of its model.</summary>
    public Vector3 Size { get; } = Size.X > 0 && Size.Y > 0 && Size.Z > 0 && float.IsFinite(Size.X + Size.Y + Size.Z) ? Size
        : throw new ArgumentOutOfRangeException(nameof(Size), Size, "Each side is above 0.");

    /// <summary>Where the middle of the box is, seen from the origin of the model.</summary>
    public Vector3 Center { get; init; }

    /// <summary>The share of the speed towards a surface that comes back, from 0 to 1.</summary>
    public float Elasticity
    {
        get;
        init => field = value is >= 0 and <= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "'elasticity' is from 0 to 1.");
    } = 0.3f;

    /// <summary>The coefficient of friction. A strike at 45 degrees loses this share of the speed along the surface.</summary>
    public float Friction { get; init => field = Projectile.CheckLength(value); } = 0.4f;
}
