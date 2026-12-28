// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>A turn of a <see cref="Cycle"/> has come.</summary>
/// <param name="Thing">Whose cycle.</param>
/// <param name="Turns">How many have come since it was last told. That is more than 1 only if the thing was away or dead, and 0 if the cycle
/// was started and begins anew.</param>
public readonly record struct CycleCame(EntityId Thing, int Turns);

/// <summary>Starts or stops a <see cref="Cycle"/> or a <see cref="Spawning.Spawner"/>. Nothing happens to one that is so already. One that is away
/// starts or stops once it is back, and this is told then.</summary>
public readonly record struct TurnCycle(EntityId Thing, bool IsOn)
{
    internal bool IsDue { get; init; }
}
