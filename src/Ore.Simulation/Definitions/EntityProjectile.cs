// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>How an entity flies that is shot, such as an arrow. Where it starts, where it goes and whom it seeks comes from whoever shoots it,
/// see <see cref="EntityDefinitions.MakeShot"/>.</summary>
/// <param name="Speed">In metres per second, above 0.</param>
/// <param name="Seconds">How long it flies if nothing stops it, above 0.</param>
public sealed record EntityProjectile(float Speed, float Seconds)
{
    /// <summary>How fast it leaves whoever shoots it, in metres per second.</summary>
    public float Speed { get; } = Projectile.CheckSpeed(Speed) > 0 ? Speed
        : throw new ArgumentOutOfRangeException(nameof(Speed), Speed, "A shot has a speed above 0.");

    /// <summary>How long it flies if nothing stops it.</summary>
    public float Seconds { get; } = Projectile.CheckLength(Seconds) > 0 ? Seconds
        : throw new ArgumentOutOfRangeException(nameof(Seconds), Seconds, "A shot flies for more than 0 seconds.");

    /// <inheritdoc cref="Projectile.Radius"/>
    public float Radius { get; init => field = Projectile.CheckLength(value); }

    /// <inheritdoc cref="Projectile.Gravity"/>
    public float Gravity { get; init => field = Projectile.CheckLength(value); }

    /// <inheritdoc cref="Projectile.Mass"/>
    public float Mass { get; init => field = Projectile.CheckLength(value); }

    /// <inheritdoc cref="Projectile.PassesThrough"/>
    public int PassesThrough
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    }

    /// <inheritdoc cref="Projectile.HitsAgainAfter"/>
    public float? HitsAgainAfter
    {
        get;
        init => field = value is not { } seconds || Projectile.CheckLength(seconds) > 0 ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "A shot hits again after more than 0 seconds.");
    }

    /// <inheritdoc cref="Projectile.TurnRate"/>
    public float? TurnRate { get; init => field = value is { } rate ? Projectile.CheckLength(rate) : null; }

    /// <inheritdoc cref="Projectile.Acceleration"/>
    public ProjectileAcceleration? Acceleration { get; init; }

    /// <inheritdoc cref="Projectile.Bounces"/>
    public ProjectileBounces? Bounces { get; init; }

    internal Projectile From(Vector3 position, Vector3 velocity, EntityId shooter, EntityId target) => new(position, velocity, Seconds)
    {
        Radius = Radius,
        Gravity = Gravity,
        Mass = Mass,
        PassesThrough = PassesThrough,
        HitsAgainAfter = HitsAgainAfter,
        TurnRate = TurnRate,
        Acceleration = Acceleration,
        Bounces = Bounces,
        Shooter = shooter,
        Target = target,
    };
}
