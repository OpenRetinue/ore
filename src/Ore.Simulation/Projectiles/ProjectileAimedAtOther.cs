// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>A projectile is aimed at somebody whom one could help. The rules of the others in their group hear it, and those of whoever steps in for them by a rule such as
/// <see cref="Abilities.Guarded"/>, at the moments of <see cref="ProjectileAimed"/>.</summary>
/// <param name="Projectile">The projectile.</param>
/// <param name="Shooter">Whose it is, or the default for nobody. They may be gone.</param>
/// <param name="Target">At whom it is aimed.</param>
public readonly record struct ProjectileAimedAtOther(EntityId Projectile, EntityId Shooter, EntityId Target);
