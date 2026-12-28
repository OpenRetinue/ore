// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;
using Ore.Simulation.Things.Moving;

namespace Ore.Simulation.Things;

/// <summary>A mechanism has left for a position, or has arrived there.</summary>
/// <param name="Thing">What has the mechanism.</param>
/// <param name="From">The position that it left.</param>
/// <param name="To">The one to which it goes.</param>
/// <param name="HasArrived">Whether it is there.</param>
public readonly record struct MechanismMoved(EntityId Thing, string From, string To, bool HasArrived)
{
    internal MechanismState State { get; init; }
}
