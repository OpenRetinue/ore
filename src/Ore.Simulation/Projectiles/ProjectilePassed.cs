// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>A projectile has flown past whom it was aimed at without striking them, and goes away from them now. It is told to them, and to the shooter as <see cref="Rules.AsSource"/>,
/// once until it is changed, turned away or aimed anew. One on a circle passes nobody.</summary>
/// <param name="Projectile">What flies. If it has struck something behind them in the same step, <see cref="ProjectileHit"/> is told first, and it may be gone.</param>
/// <param name="Point">Where its middle was nearest to theirs.</param>
/// <param name="Distance">How far from their body that is, in metres.</param>
/// <param name="Shooter">Who has shot it, or the default for nobody.</param>
/// <param name="Target">Whom it was aimed at.</param>
public readonly record struct ProjectilePassed(EntityId Projectile, Vector3 Point, float Distance, EntityId Shooter, EntityId Target);
