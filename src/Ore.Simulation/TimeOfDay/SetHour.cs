// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.TimeOfDay;

/// <summary>Sets the hour of the present day, forward or back, without anything of the time between, such as for the start of a chapter or for a scene. No hour strikes, also none that is still to
/// strike after a <see cref="PassTime"/>.</summary>
/// <param name="World">The <see cref="Simulation.World.Entity"/>.</param>
/// <param name="Hour">From 0 to below 24.</param>
public readonly record struct SetHour(EntityId World, float Hour);

internal sealed class SetHourOperation(WorldClock clock) : ClockOperation<SetHour>(clock)
{
    protected override ClockChange HowOf(in SetHour request) => ClockChange.Set;

    protected override EntityId WorldOf(in SetHour request) => request.World;

    protected override Refusal? FindFault(in SetHour request, WorldView world) => WorldClock.IsHour(request.Hour) ? null : NoHour;

    protected override ClockState TurnFrom(in SetHour request, in ClockState state, ClockFace face)
    {
        long time = (state.Time / face.TicksPerDay * face.TicksPerDay) + face.Find(request.Hour);
        return state with { Time = time, Struck = time };
    }
}
