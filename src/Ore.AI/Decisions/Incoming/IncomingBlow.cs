// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.State;

namespace Ore.AI.Decisions.Incoming;

/// <summary>The blow of an enemy that somebody has noticed while the enemy winds up for it.</summary>
/// <param name="Action">The action of the enemy, or the default for none.</param>
/// <param name="NoticedAt">The tick from which on they know of it, once their reaction time has passed.</param>
/// <param name="LandsAt">The tick in which it lands.</param>
internal readonly record struct IncomingBlow(WeakId Action, long NoticedAt, long LandsAt)
{
    [NoAllocation]
    public bool IsComing(WorldView world) => LandsAt >= world.Tick && world.TryResolve(Action, out EntityId action) && Abilities.IsWindingUp(world, action);
}
