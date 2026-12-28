// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Whoever is thrown from the air has struck somebody on the way, and falls to the ground from there. It is told to the rules of both.</summary>
/// <param name="Body">Who was thrown.</param>
/// <param name="Other">Whom they struck.</param>
/// <param name="Jump">The use of the rule <see cref="Movement.Jump"/> that ends with it.</param>
/// <param name="Source">Who threw them, or the default for nobody. They may be gone.</param>
/// <param name="Speed">How fast the two came together, in metres per second.</param>
public readonly record struct Collided(EntityId Body, EntityId Other, EntityId Jump, EntityId Source, float Speed);
