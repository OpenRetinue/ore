// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>A projectile has bounced off a wall or the ground, see <see cref="ProjectileBounces"/>. There is no <see cref="ProjectileHit"/> then.</summary>
/// <remarks>The projectile is told, and whom it is aimed at.</remarks>
/// <param name="Projectile">What has bounced.</param>
/// <param name="Piece">The piece of ground, as in <see cref="Ore.Physics.SolidHit"/>.</param>
/// <param name="Point">Where its middle was.</param>
/// <param name="Normal">The direction away from the surface, of length 1.</param>
/// <param name="Velocity">How it flew when it struck.</param>
/// <param name="VelocityAfter">How it flies on, from the next step.</param>
public readonly record struct ProjectileBounced(EntityId Projectile, ulong? Piece, Vector3 Point, Vector3 Normal, Vector3 Velocity, Vector3 VelocityAfter);
