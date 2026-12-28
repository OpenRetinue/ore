// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Told when a body comes down from a <see cref="Jump"/> or a fall, in the step in which it touches the ground. A jump that was ended in the air, a ragdoll and whoever
/// is put somewhere else on the way do not land.</summary>
/// <param name="Body">Who lands.</param>
/// <param name="Jump">The use of the rule <see cref="Movement.Jump"/>.</param>
/// <param name="Source">Who caused it, such as whoever pushed the body over an edge, or the default for nobody.</param>
/// <param name="Height">How far the landing is below the takeoff, in metres, or 0 if it is not below.</param>
/// <param name="Speed">How fast it comes down at the landing, in metres per second.</param>
/// <param name="IsFall">Whether it was a fall and no jump of its own.</param>
public readonly record struct Landed(EntityId Body, EntityId Jump, EntityId Source, float Height, float Speed, bool IsFall);
