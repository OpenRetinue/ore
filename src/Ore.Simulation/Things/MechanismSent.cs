// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;
using Ore.Simulation.Things.Moving;

namespace Ore.Simulation.Things;

/// <summary>A mechanism was sent to a position, or was there already.</summary>
/// <param name="Thing">What has the mechanism.</param>
/// <param name="From">The position that it leaves, if it leaves now.</param>
/// <param name="To">Where it was sent.</param>
/// <param name="LeavesNow">Whether it leaves now. Otherwise it was there, goes there already, arrives
/// somewhere else first, waits for somebody who stands in the way, or is away.</param>
public readonly record struct MechanismSent(EntityId Thing, string From, string To, bool LeavesNow)
{
    /// <summary>Whether it was to be somewhere else before. Only then is this told.</summary>
    public bool HasChanged { get; init; }

    internal MechanismState State { get; init; }
}
