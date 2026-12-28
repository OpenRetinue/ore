// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;
using Ore.Simulation.Things.Using;

namespace Ore.Simulation.Things;

/// <summary>Asks for a thing with the rule <see cref="Usable"/> to be locked or unlocked. <see cref="LockSet"/> is told.</summary>
public readonly record struct SetLock(EntityId Thing, bool IsLocked);

/// <summary>A thing is locked or unlocked now.</summary>
public readonly record struct LockSet(EntityId Thing, bool IsLocked)
{
    internal UsableState State { get; init; }
}
