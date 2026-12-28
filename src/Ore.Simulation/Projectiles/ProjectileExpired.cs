// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>The time of a projectile is over, and it is removed. It is told to the projectile and to the target, and to the shooter as
/// <see cref="Rules.AsSource"/>.</summary>
/// <param name="Projectile">What has flown.</param>
/// <param name="Point">Where it is.</param>
/// <param name="Velocity">How it flew at the end.</param>
/// <param name="Shooter">Who has shot it, or the default for nobody.</param>
/// <param name="Target">Whom it was aimed at, or the default for nobody.</param>
public readonly record struct ProjectileExpired(
    EntityId Projectile, Vector3 Point, Vector3 Velocity, EntityId Shooter, EntityId Target)
{
    /// <summary>Whether it had struck its target or flown past them before.</summary>
    public bool IsPastTarget { get; init; }
}
