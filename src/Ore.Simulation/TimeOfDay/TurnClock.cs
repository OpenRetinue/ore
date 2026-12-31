// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.TimeOfDay;

/// <summary>Lets the clock run or stand still. Nothing happens if it does so already.</summary>
/// <param name="World">The <see cref="Simulation.World.Entity"/>.</param>
/// <param name="Runs">Whether it runs from now on.</param>
public readonly record struct TurnClock(EntityId World, bool Runs);

internal sealed class TurnClockOperation(WorldClock clock) : ClockOperation<TurnClock>(clock)
{
    protected override ClockChange HowOf(in TurnClock request) => request.Runs ? ClockChange.Started : ClockChange.Stopped;

    protected override EntityId WorldOf(in TurnClock request) => request.World;

    protected override ClockState TurnFrom(in TurnClock request, in ClockState state, ClockFace face) => state with { Runs = request.Runs };
}
