// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>A projectile flies another way than before, as <see cref="ChangeProjectile"/> has asked.</summary>
/// <param name="Projectile">The projectile.</param>
/// <param name="Before">What it was.</param>
/// <param name="After">What it is now.</param>
public readonly record struct ProjectileChanged(EntityId Projectile, Projectile Before, Projectile After);
