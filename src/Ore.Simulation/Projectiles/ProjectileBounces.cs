// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Simulation.Projectiles;

/// <summary>Lets a projectile fly on from a wall or the ground, by the angle at which it came. It ends at the first that it strikes after the last bounce.</summary>
/// <param name="Most">How often at most, from 1.</param>
[method: JsonConstructor]
public readonly record struct ProjectileBounces(int Most)
{
    /// <summary>How often it still bounces, from 1.</summary>
    public int Most { get; init => field = CheckMost(value); } = CheckMost(Most);

    /// <summary>The share of the speed towards the surface that comes back, above 0 and up to 1.</summary>
    public float Elasticity
    {
        get;
        init => field = value is > 0 and <= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "'elasticity' is above 0 and at most 1.");
    } = 1;

    /// <summary>The share of the speed along the surface that is lost, from 0 to below 1.</summary>
    public float Friction
    {
        get;
        init => field = value is >= 0 and < 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "'friction' is from 0 to below 1.");
    }

    private static int CheckMost(int most) => most >= 1 ? most : throw new ArgumentOutOfRangeException(nameof(most), most, "It bounces at least once.");
}
