// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.AI.Decisions.Incoming;

/// <summary>Asks what somebody knows of the blows for which enemies wind up.</summary>
internal static class IncomingBlows
{
    /// <summary>What formulas call <see cref="GetSecondsToNext"/>.</summary>
    internal const string Name = "seconds_to_blow";

    /// <summary>How soon the blow lands that somebody has noticed, or infinity if they know of none or it was broken off.</summary>
    [NoAllocation]
    public static float GetSecondsToNext(WorldView world, EntityId who) =>
        Brains.TryFind(world, who, out _, out _, out BrainState state) && world.Tick >= state.Incoming.NoticedAt && state.Incoming.IsComing(world)
            ? (state.Incoming.LandsAt - world.Tick) / (float)world.TicksPerSecond
            : float.PositiveInfinity;
}
