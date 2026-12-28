// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Simulation.Projectiles;

/// <summary>Lets a projectile change its speed along its own direction, until it has the final one.</summary>
/// <param name="Rate">In metres per second squared, or 0 for none.</param>
/// <param name="FinalSpeed">In metres per second. It can also be lower than the speed before. At 0 the projectile hangs in the air until its
/// time ends or something changes it.</param>
[method: JsonConstructor]
public readonly record struct ProjectileAcceleration(float Rate, float FinalSpeed)
{
    /// <summary>How fast its speed changes, in metres per second squared, 0 or more.</summary>
    public float Rate { get; init => field = Projectile.CheckLength(value); } = Projectile.CheckLength(Rate);

    /// <summary>The speed at which it stops changing, in metres per second.</summary>
    public float FinalSpeed { get; init => field = Projectile.CheckSpeed(value); } = Projectile.CheckSpeed(FinalSpeed);

    /// <summary>How far something flies in some time, in metres.</summary>
    /// <param name="speed">Its speed before, in metres per second, 0 or more.</param>
    /// <param name="seconds">The time, 0 or more.</param>
    [NoAllocation]
    public float GetMeters(float speed, float seconds) => GetMeters(speed, seconds, out _);

    [NoAllocation]
    internal float GetMeters(float speed, float seconds, out float speedAfter)
    {
        float changing = Math.Min(seconds, GetSecondsOfChange(speed));
        speedAfter = changing < seconds ? FinalSpeed : speed + MathF.CopySign(Rate * seconds, FinalSpeed - speed);
        return ((speed + speedAfter) / 2 * changing) + (speedAfter * (seconds - changing));
    }

    /// <summary>When something has flown so far, in seconds, or infinity if it stops before.</summary>
    /// <param name="speed">Its speed before, in metres per second, 0 or more.</param>
    /// <param name="meters">How far.</param>
    [NoAllocation]
    public float GetSeconds(float speed, float meters)
    {
        if (meters <= 0)
        {
            return 0;
        }
        float changing = GetSecondsOfChange(speed);
        float metersOfChange = changing > 0 ? (speed + FinalSpeed) / 2 * changing : 0;
        if (meters > metersOfChange)
        {
            return FinalSpeed > 0 ? changing + ((meters - metersOfChange) / FinalSpeed) : float.PositiveInfinity;
        }
        float squared = (speed * speed) + (2 * MathF.CopySign(Rate, FinalSpeed - speed) * meters);
        // Unlike the difference of the speeds over the rate, this loses nothing at a small rate.
        return 2 * meters / (speed + MathF.Sqrt(MathF.Max(squared, 0)));
    }

    private float GetSecondsOfChange(float speed) => speed == FinalSpeed ? 0 : Math.Abs(FinalSpeed - speed) / Rate;
}
