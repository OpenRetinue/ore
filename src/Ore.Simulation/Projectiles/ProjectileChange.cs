// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>How a projectile has flown in a step, for the host to draw. One that is created and hits in the same step is in the list once,
/// with its whole way.</summary>
/// <param name="Projectile">The projectile. Its states can be read until the next step, also when it is gone.</param>
/// <param name="Causes">Why it is in the list.</param>
/// <param name="PositionBefore">Where it was before the step.</param>
/// <param name="Position">Where it is now, or where it was stopped. It is drawn on the straight line between the two.</param>
/// <param name="Velocity">How it flies, or how it flew when it was stopped.</param>
/// <param name="Fraction">The part of the step after which it was stopped, or 1.</param>
/// <param name="Body">Who was struck by the hit that has stopped it, or the default for a wall, the ground or no such hit.</param>
/// <param name="Normal">The direction away from what that hit has struck, or zero without one.</param>
public readonly record struct ProjectileChange(
    EntityId Projectile,
    ProjectileChangeCauses Causes,
    Vector3 PositionBefore,
    Vector3 Position,
    Vector3 Velocity,
    float Fraction,
    EntityId Body,
    Vector3 Normal);
