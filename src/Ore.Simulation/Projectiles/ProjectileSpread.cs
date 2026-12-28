// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Projectiles;

/// <summary>Turns the velocity with which something leaves, and keeps its speed.</summary>
public static class ProjectileSpread
{
    /// <summary>Turns it by chance, for whoever does not aim well. Every direction within the angle is equally likely.</summary>
    /// <param name="velocity">Where it was aimed.</param>
    /// <param name="maxRadians">The greatest angle from there, up to half a turn.</param>
    /// <param name="random">Two numbers are drawn, also without an angle.</param>
    public static Vector3 Scatter(Vector3 velocity, float maxRadians, RandomNumbers random)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (!(maxRadians >= 0 && maxRadians <= MathF.PI))
        {
            throw new ArgumentOutOfRangeException(nameof(maxRadians), maxRadians, "It is from 0 to half a turn.");
        }

        // The area of a cap of a sphere grows evenly with its height, so a height is drawn and not an angle.
        double height = random.NextDouble() * (1 - Math.Cos(maxRadians));
        double around = random.NextDouble() * Math.Tau;
        float speed = velocity.Length();
        if (height == 0 || speed == 0)
        {
            return velocity;
        }
        Vector3 forward = velocity / speed;
        Vector3 side = Vector3.Normalize(Vector3.Cross(forward, Math.Abs(forward.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        Vector3 up = Vector3.Cross(side, forward);
        double across = Math.Sqrt(height * (2 - height));
        return speed * (((float)(1 - height) * forward)
            + ((float)(across * Math.Cos(around)) * side)
            + ((float)(across * Math.Sin(around)) * up));
    }

    /// <summary>Turns it about the vertical and then up or down.</summary>
    /// <param name="velocity">Where it was aimed.</param>
    /// <param name="sidewaysRadians">The angle about the vertical, to the one side or below 0 to the other.</param>
    /// <param name="upwardRadians">The angle up, or down below 0.</param>
    public static Vector3 Turn(Vector3 velocity, float sidewaysRadians, float upwardRadians)
    {
        Vector3 turned = Vector3.Transform(velocity, Quaternion.CreateFromAxisAngle(Vector3.UnitY, sidewaysRadians));
        Vector3 side = Vector3.Cross(turned, Vector3.UnitY);
        side = side.LengthSquared() > 0 ? Vector3.Normalize(side) : Vector3.UnitX;
        return Vector3.Transform(turned, Quaternion.CreateFromAxisAngle(side, upwardRadians));
    }

    /// <summary>Turns one of several that leave together, so that they spread evenly about the vertical.</summary>
    /// <param name="velocity">Of the middle of the fan.</param>
    /// <param name="index">Which one, from 0.</param>
    /// <param name="count">How many there are. A single one goes to the middle.</param>
    /// <param name="radians">The angle between the first and the last, up to a full turn. With a full turn they go all around,
    /// and the first and the last are not in the same direction.</param>
    public static Vector3 Fan(Vector3 velocity, int index, int count, float radians)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, count);
        if (!(radians >= 0 && radians <= MathF.Tau))
        {
            throw new ArgumentOutOfRangeException(nameof(radians), radians, "It is from 0 to a full turn.");
        }
        int gaps = radians == MathF.Tau ? count : count - 1;
        if (gaps == 0)
        {
            return velocity;
        }
        float angle = radians * (((float)index / gaps) - ((count - 1) / (2f * gaps)));
        return Vector3.Transform(velocity, Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle));
    }
}
