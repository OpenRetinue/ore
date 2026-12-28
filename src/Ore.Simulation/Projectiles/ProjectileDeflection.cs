// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>What became of a projectile that was turned away.</summary>
public enum DeflectionResult
{
    /// <summary>It is gone.</summary>
    Vanishes,

    /// <summary>It falls to the ground.</summary>
    Falls,

    /// <summary>It flies another way.</summary>
    Turns,
}

/// <summary>What <see cref="IDeflectProjectiles"/> makes of a projectile. If it flies on, it is that of <see cref="Shooter"/>, and has struck nobody but whoever it would have struck.</summary>
public readonly record struct ProjectileDeflection : IHasChance
{
    private ProjectileDeflection(DeflectionResult result, Vector3? velocity) => (Result, Velocity, Chance) = (result, velocity, 1);

    /// <summary>It is gone.</summary>
    public static ProjectileDeflection Vanish() => new(DeflectionResult.Vanishes, null);

    /// <summary>It is gone too, and what draws it can let it fall.</summary>
    public static ProjectileDeflection Fall() => new(DeflectionResult.Falls, null);

    /// <summary>It falls from where it is, and strikes what it lands on.</summary>
    /// <param name="gravity">In metres per second squared, above 0.</param>
    /// <param name="seconds">How long it falls at most.</param>
    public static ProjectileDeflection Drop(float gravity, float seconds) => new(DeflectionResult.Falls, Vector3.Zero) { Gravity = gravity, Seconds = seconds };

    /// <summary>It flies another way.</summary>
    /// <param name="velocity">In metres per second.</param>
    /// <exception cref="ArgumentException">Nothing can fly with that velocity.</exception>
    public static ProjectileDeflection Turn(Vector3 velocity) => Projectile.CanFlyWith(velocity) ? new(DeflectionResult.Turns, velocity)
        : throw new ArgumentException($"Nothing can fly with {velocity}.", nameof(velocity));

    /// <summary>What becomes of it.</summary>
    public DeflectionResult Result { get; }

    /// <summary>How it flies on, or null if it is gone.</summary>
    public Vector3? Velocity { get; }

    /// <summary>How likely it is, where 1 is always. Nothing is drawn for 0 or less, or for 1 or more.</summary>
    public double Chance { get; init; }

    /// <summary>Whom it is aimed at from now on, or the default for nobody.</summary>
    public EntityId Target { get; init; }

    /// <summary>Whose it is from now on, where the default is nobody, or null for whoever it would have struck. One that a volume has turned is nobody's then.</summary>
    public EntityId? Shooter { get; init; }

    /// <summary>By how much one that flies another way misses. It is drawn after <see cref="Chance"/>, and only if the projectile is turned.</summary>
    public ProjectileStraying Straying
    {
        get;
        init => field = value.IsFinite ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "It is finite.");
    }

    /// <summary>How long it still flies, in seconds above 0, or null for what it has left.</summary>
    public float? Seconds
    {
        get;
        init => field = value is not { } seconds || (seconds > 0 && float.IsFinite(seconds)) ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "It is finite and above 0.");
    }

    internal float? Gravity { get; private init => field = value is { } gravity ? Projectile.CheckLength(gravity) : null; }
}
