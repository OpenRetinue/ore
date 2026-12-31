// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.TimeOfDay;

/// <summary>Lets time pass at once: by some <see cref="Hours"/>, or up to the next time that it is an hour, <see cref="Until"/>. It moves the clock and nothing else, so cooldowns and effects
/// do not go on.</summary>
/// <param name="World">The <see cref="Simulation.World.Entity"/>.</param>
public readonly record struct PassTime(EntityId World)
{
    /// <summary>How many hours pass, above 0, or null with <see cref="Until"/>.</summary>
    public float? Hours { get; init; }

    /// <summary>The hour, from 0 to below 24, at which it ends. If it is that hour now, a whole day passes. Null with <see cref="Hours"/>.</summary>
    public float? Until { get; init; }
}

internal sealed class PassTimeOperation(WorldClock clock) : ClockOperation<PassTime>(clock)
{
    private static readonly Refusal NeedsOne = new("time passes either by some hours or until an hour") { IsMistake = true };
    private static readonly Refusal NotForward = new("time passes only forward, by more than 0 hours") { IsMistake = true };
    private static readonly Refusal TooFar = new("the world has no day that is so late") { IsMistake = true };

    protected override ClockChange HowOf(in PassTime request) => ClockChange.Passed;

    protected override EntityId WorldOf(in PassTime request) => request.World;

    protected override Refusal? FindFault(in PassTime request, WorldView world)
    {
        if (request.Hours is null == request.Until is null)
        {
            return NeedsOne;
        }
        if (request.Until is { } until)
        {
            return WorldClock.IsHour(until) ? null : NoHour;
        }
        ClockFace face = Clock.FaceOf(world);
        double days = Clock.StateOf(world).At(world.Tick) / (double)face.TicksPerDay;
        return !(request.Hours > 0) ? NotForward : days + (request.Hours.Value / 24d) >= WorldClock.LastDay - 1 ? TooFar : null;
    }

    protected override ClockState TurnFrom(in PassTime request, in ClockState state, ClockFace face) =>
        state with { Time = request.Until is { } hour ? face.FindNext(state.Time, hour) : state.Time + (long)face.CountTicks(request.Hours!.Value) };
}
