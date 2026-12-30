// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>What makes an entity fly, such as an arrow or a ball of fire. It has no body, and it does no harm by itself: a rule on it
/// hears <see cref="ProjectileHit"/> and asks for what is to happen.</summary>
/// <remarks>Let it start inside the body of the shooter. The tip of a weapon can be behind a wall or behind the target.</remarks>
public readonly record struct Projectile
{
    /// <param name="position">Where it starts, in world coordinates.</param>
    /// <param name="velocity">In metres per second.</param>
    /// <param name="seconds">How long it flies if nothing stops it, above 0.</param>
    /// <exception cref="ArgumentException">A number is not finite or the speed far too high, or the time is not above 0.</exception>
    public Projectile(Vector3 position, Vector3 velocity, float seconds)
    {
        if (!BodyBounds.IsFinite(position) || !CanFlyWith(velocity) || !(seconds > 0 && float.IsFinite(seconds)))
        {
            throw new ArgumentException($"Nothing can fly from {position} with {velocity} for {seconds} seconds.");
        }
        Position = position;
        Velocity = velocity;
        Seconds = seconds;
    }

    /// <summary>Where its middle is, in world coordinates. That of a new one is where it starts.</summary>
    public Vector3 Position { get; }

    /// <summary>How it flies, in metres per second.</summary>
    public Vector3 Velocity { get; internal init; }

    /// <summary>How long it still flies.</summary>
    public float Seconds { get; internal init; }

    /// <summary>In metres. It counts against bodies, if nothing solid is between them and the middle. Walls and the ground stop the
    /// middle only.</summary>
    public float Radius { get; init => field = CheckLength(value); }

    /// <summary>How fast it falls, in metres per second squared, or 0 for a straight line. It does not count for one that follows or
    /// accelerates.</summary>
    public float Gravity { get; init => field = CheckLength(value); }

    /// <summary>In kilograms, for the push that <see cref="ProjectileHit.Push"/> tells, or 0 for none.</summary>
    public float Mass { get; init => field = CheckLength(value); }

    /// <summary>Who has shot it, or the default for nobody. They may be gone.</summary>
    public EntityId Shooter { get; init; }

    /// <summary>Whom it was aimed at, or the default for nobody. They may be gone. They hear how it ends even if it misses them.</summary>
    public EntityId Target { get; init; }

    /// <summary>How many bodies it still goes through after it has struck them. It strikes each one once, unless <see cref="HitsAgainAfter"/> says otherwise.</summary>
    public int PassesThrough
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    }

    /// <summary>After how many seconds it can strike the same body again, above 0, or null for one that strikes each once. Each time counts for <see cref="PassesThrough"/>.</summary>
    public float? HitsAgainAfter
    {
        get;
        init => field = value is not { } seconds || (seconds > 0 && float.IsFinite(seconds)) ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "It is finite and above 0.");
    }

    /// <summary>The greatest angle by which it turns towards the middle of its target, in radians per second, or null or 0 for one
    /// that does not follow. It flies on straight once it has struck the target, with
    /// <see cref="HitsAgainAfter"/> until it can strike them again, or while the target is dead, away or gone.</summary>
    public float? TurnRate { get; init => field = value is { } rate && CheckLength(rate) > 0 ? rate : null; }

    /// <summary>How its speed changes, or null or a rate of 0 for one that keeps its speed.</summary>
    public ProjectileAcceleration? Acceleration { get; init => field = value is { Rate: > 0 } ? value : null; }

    /// <summary>The circle on which it flies from the first step on, or null for none. Let it start at
    /// <see cref="ProjectileCircle.GetPoint"/>, since nothing is struck between its first position and the circle.</summary>
    public ProjectileCircle? Circle
    {
        get;
        init => field = value is not { IsPossible: false } ? value
            : throw new ArgumentException($"Nothing can fly on {value}.", nameof(value));
    }

    /// <summary>How it bounces off walls and the ground, or null for one that ends there.</summary>
    public ProjectileBounces? Bounces { get; init; }

    /// <summary>How often it was turned away, see <see cref="IDeflectProjectiles"/>. One that comes out of another can take over the number.</summary>
    public int Deflections
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    }

    /// <summary>Where it was turned away, has bounced or was let go by whoever held it, whichever was last, in world coordinates, or null if it never was. A blow counts as coming from there.</summary>
    public Vector3? DeflectedAt { get; internal init; }

    /// <summary>Where its blows come from in place of where it was shot: <see cref="DeflectedAt"/>, or the middle of the body that holds it on its circle. Null for
    /// where it was shot.</summary>
    public BlowStart? FindBlowOrigin(WorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Circle is { IsHeld: true } circle && world.Exists(circle.Around) && world.TryGetTarget(circle.Around, out TargetShape holder) ? new(holder.Middle, holder.Bottom.Y)
            : DeflectedAt is { } point ? new(point) : null;
    }

    // Its square has to be finite, so that no place on the way is infinite.
    internal static bool CanFlyWith(Vector3 velocity) => float.IsFinite(velocity.LengthSquared());

    internal static float CheckSpeed(float value) =>
        value >= 0 && CanFlyWith(new(value, 0, 0)) ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "It is not negative and not far too high.");

    internal static float CheckLength(float value) =>
        value >= 0 && float.IsFinite(value) ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "It is finite and not negative.");
}
