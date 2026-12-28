// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>Somebody has turned a projectile away that would have struck them, or a volume one that came to its surface. There is no <see cref="ProjectileHit"/> then.</summary>
/// <remarks>The projectile is told, whoever turned it, and whom it was aimed at before. The shooter before is told as <see cref="Rules.AsSource"/>. Whom it is aimed
/// at now hears <see cref="ProjectileAimed"/>.</remarks>
/// <param name="Projectile">What was turned. It is removed after this if <see cref="VelocityAfter"/> is null.</param>
/// <param name="By">Who turned it, whose projectile it is from now on, or the volume.</param>
/// <param name="Rule">The rule that did it, which may have ended with it.</param>
/// <param name="Shooter">Whose it was before, or the default for nobody. They may be gone.</param>
/// <param name="Target">Whom it is aimed at now, or the default for nobody.</param>
/// <param name="Result">What becomes of it.</param>
/// <param name="Point">Where its middle is.</param>
/// <param name="Velocity">How it flew.</param>
/// <param name="VelocityAfter">How it flies on, or null if it is gone.</param>
public readonly record struct ProjectileDeflected(
    EntityId Projectile,
    EntityId By,
    EntityId Rule,
    EntityId Shooter,
    EntityId Target,
    DeflectionResult Result,
    Vector3 Point,
    Vector3 Velocity,
    Vector3? VelocityAfter);
