// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>Asks for a <see cref="Mechanism"/> to go to a position. <see cref="MechanismMoved"/> is told when it leaves and when it arrives.
/// </summary>
/// <remarks>One that is on its way arrives first and then goes there. Only the last of several wishes counts.</remarks>
/// <param name="Thing">What has the mechanism.</param>
/// <param name="Position">The name of the position.</param>
public readonly record struct MoveMechanism(EntityId Thing, string Position);
