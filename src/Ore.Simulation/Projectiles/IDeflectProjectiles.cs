// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>Turns away projectiles that are about to strike the owner, or whoever wears it, such as a shield that sends arrows back.</summary>
/// <remarks>The rules of a body are asked in the order in which they were attached, before <see cref="ProjectileHit"/>. The first that turns the projectile ends the
/// question, and then nobody is struck.
/// <para>A volume that has such a rule is asked about each projectile that comes to its surface from outside, once unless it turns it. What begins inside has crossed nothing.</para></remarks>
public interface IDeflectProjectiles
{
    /// <summary>Says what becomes of a projectile, or null to let it strike. What the answer uses up counts only if the projectile is turned.</summary>
    /// <param name="rule">The use of the rule, with its owner and the state of the world.</param>
    /// <param name="arriving">The projectile, where it touches them.</param>
    ProjectileDeflection? Deflect(RuleAnswer rule, in ArrivingProjectile arriving);
}

/// <summary>A projectile that is about to strike a body, or to enter a volume.</summary>
/// <param name="Id">The projectile.</param>
/// <param name="Body">Whom or which volume it touches, who is not always the owner of the rule that is asked.</param>
/// <param name="Normal">The direction away from the surface, of length 1.</param>
/// <param name="Projectile">Where it is and how it flies.</param>
public readonly record struct ArrivingProjectile(EntityId Id, EntityId Body, Vector3 Normal, Projectile Projectile);
