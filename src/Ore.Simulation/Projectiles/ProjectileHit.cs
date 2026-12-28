// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>A projectile has struck a body, a wall or the ground. Afterwards it is removed, unless it passes through or a rule has asked
/// for <see cref="ChangeProjectile"/> in reaction.</summary>
/// <remarks>The projectile is told, the body, and the target even if something else was struck, so compare <see cref="Body"/> with the
/// owner of the rule. The shooter is told as <see cref="Rules.AsSource"/>.</remarks>
/// <param name="Projectile">What has struck.</param>
/// <param name="Body">Who was struck, also a volume that has life, or the default for a wall or the ground.</param>
/// <param name="Piece">The piece of ground that was struck, as in <see cref="Ore.Physics.SolidHit"/>, also if a volume that has life closes it, or null for a body.</param>
/// <param name="Point">Where the middle of the projectile was.</param>
/// <param name="Normal">The direction away from the surface, of length 1.</param>
/// <param name="Velocity">How it flew when it struck.</param>
/// <param name="Mass">Its mass in kilograms, or 0 for none.</param>
/// <param name="Shooter">Who has shot it, or the default for nobody.</param>
/// <param name="Target">Whom it was aimed at, or the default for nobody.</param>
public readonly record struct ProjectileHit(
    EntityId Projectile,
    EntityId Body,
    ulong? Piece,
    Vector3 Point,
    Vector3 Normal,
    Vector3 Velocity,
    float Mass,
    EntityId Shooter,
    EntityId Target)
{
    /// <summary>Whether it had struck its target or flown past them before.</summary>
    public bool IsPastTarget { get; init; }

    /// <summary>What it gives to a <see cref="Strike.Push"/>, in kilogram metres per second. That of a real arrow hardly moves
    /// anybody, so a game may want another number.</summary>
    public Vector3 Push => Velocity * Mass;
}
