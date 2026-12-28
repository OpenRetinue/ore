// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>Asks for a projectile to fly another way. What is null stays as it is. In reaction to <see cref="ProjectileHit"/> it keeps the projectile, such as one
/// that glances off or is thrown back, which flies on from there in the next step. Its rules and its state stay as they are.</summary>
/// <param name="Projectile">The projectile.</param>
/// <param name="Velocity">The new velocity, such as from <see cref="ProjectileBounce.Reflect"/>. Off a wall it needs one, or it strikes the wall
/// again. One that circles is let go with it.</param>
public readonly record struct ChangeProjectile(EntityId Projectile, Vector3? Velocity = null)
{
    /// <summary>Whose shot it is from now on, or null for no change.</summary>
    public EntityId? Shooter { get; init; }

    /// <summary>Whom it is aimed at from now on, the default for nobody, or null for no change.</summary>
    public EntityId? Target { get; init; }

    /// <summary>Whether it forgets whom it has struck, so that it can follow and strike them again, such as a boomerang on its way back. In
    /// reaction to a hit this counts for that one too.</summary>
    public bool ForgetsStruck { get; init; }

    /// <summary>How long it still flies from now on, in seconds above 0.</summary>
    public float? Seconds
    {
        get;
        init => field = value is not { } seconds || (seconds > 0 && float.IsFinite(seconds)) ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "It is finite and above 0.");
    }

    /// <summary>How fast it turns towards its target from now on, in radians per second, or 0 to follow no longer.</summary>
    public float? TurnRate { get; init => field = value is { } rate ? Projectiles.Projectile.CheckLength(rate) : null; }

    /// <summary>How its speed changes from now on. A rate of 0 keeps the speed that it has.</summary>
    public ProjectileAcceleration? Acceleration { get; init; }

    /// <summary>The circle on which it flies from the next step on. It is refused together with a velocity.</summary>
    public ProjectileCircle? Circle { get; init; }
}
