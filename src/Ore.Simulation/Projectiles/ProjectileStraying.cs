// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;

namespace Ore.Simulation.Projectiles;

/// <summary>By how much something that flies misses its aim by chance. The default is not at all.</summary>
/// <param name="SidewaysRadians">The greatest angle about the vertical, to either side.</param>
/// <param name="UpwardRadians">The greatest angle up or down.</param>
/// <param name="Chance">How likely it strays at all, where 1 is always.</param>
[method: JsonConstructor]
public readonly record struct ProjectileStraying(float SidewaysRadians, float UpwardRadians, float Chance)
{
    internal bool IsFinite => float.IsFinite(SidewaysRadians) && float.IsFinite(UpwardRadians) && float.IsFinite(Chance);

    /// <summary>Makes it of what a formula gives. What is above a bound counts as the bound, and what is below 0 or no number as 0.</summary>
    /// <param name="sideways">The greatest angle about the vertical, in degrees up to 180.</param>
    /// <param name="upward">The greatest angle up or down, in degrees up to 180.</param>
    /// <param name="chance">How likely it strays at all, up to 1.</param>
    public static ProjectileStraying FromDegrees(float sideways, float upward, float chance) =>
        new(Limit(sideways, 180) * MathF.PI / 180, Limit(upward, 180) * MathF.PI / 180, Limit(chance, 1));

    /// <summary>Turns a velocity by angles that are drawn evenly within the bounds, apart from each other.</summary>
    /// <param name="velocity">Where it was aimed.</param>
    /// <param name="random">Nothing is drawn for what cannot happen or always does.</param>
    public Vector3 Turn(Vector3 velocity, RandomNumbers random)
    {
        ArgumentNullException.ThrowIfNull(random);
        if ((SidewaysRadians == 0 && UpwardRadians == 0) || Chance <= 0 || (Chance < 1 && random.NextDouble() >= Chance))
        {
            return velocity;
        }
        float sideways = DrawAngle(random, SidewaysRadians);
        return ProjectileSpread.Turn(velocity, sideways, DrawAngle(random, UpwardRadians));
    }

    private static float Limit(float value, float most) => value > 0 ? Math.Min(value, most) : 0;

    private static float DrawAngle(RandomNumbers random, float most) => most == 0 ? 0 : most * (float)((2 * random.NextDouble()) - 1);
}
