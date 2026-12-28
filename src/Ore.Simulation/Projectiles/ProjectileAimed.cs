// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>A projectile is aimed at somebody, who is told: from its beginning, or since it was changed or turned away. It may be far away still.</summary>
/// <param name="Projectile">The projectile.</param>
/// <param name="Shooter">Whose it is, or the default for nobody. They may be gone.</param>
public readonly record struct ProjectileAimed(EntityId Projectile, EntityId Shooter);
