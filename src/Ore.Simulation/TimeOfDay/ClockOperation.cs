// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.TimeOfDay;

/// <summary>What came of <see cref="PassTime"/>, <see cref="SetHour"/> or <see cref="TurnClock"/>.</summary>
public readonly record struct ClockTurned
{
    /// <summary>What was told, or would have been if anything had changed.</summary>
    public ClockChanged Change { get; internal init; }

    /// <summary>Whether anything has changed. A clock that runs already is not started again.</summary>
    public bool HasChanged { get; internal init; }

    internal ClockState State { get; init; }

    internal FactSet Day { get; init; }

    internal FactSet Part { get; init; }
}

/// <summary>Turns the clock with its facts. Whatever is due by it is told by <see cref="KeepClockRule"/> from the next step on.</summary>
internal abstract class ClockOperation<TRequest>(WorldClock clock) : Operation<TRequest, ClockTurned>
    where TRequest : struct
{
    protected static readonly Refusal NoHour = new("an hour is from 0 to below 24") { IsMistake = true };

    private static readonly Refusal NotTheWorld = new("only the world has a clock") { IsMistake = true };

    protected WorldClock Clock { get; } = clock;

    protected abstract ClockChange HowOf(in TRequest request);

    protected abstract EntityId WorldOf(in TRequest request);

    protected virtual Refusal? FindFault(in TRequest request, WorldView world) => null;

    /// <summary>The clock after the request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="state">The clock as if it was last turned now.</param>
    /// <param name="face">Where the hours lie.</param>
    protected abstract ClockState TurnFrom(in TRequest request, in ClockState state, ClockFace face);

    protected internal sealed override void Describe(in TRequest request, OperationScope scope) => Clock.Describe(WorldOf(request), scope);

    protected internal sealed override Refusal? Check(in TRequest request, WorldView world) => WorldOf(request) != world.Entity ? NotTheWorld : FindFault(request, world);

    protected internal sealed override ClockTurned Resolve(in TRequest request, OperationRolls rolls)
    {
        WorldView world = rolls.World;
        ClockFace face = Clock.FaceOf(world);
        ClockState before = Clock.StateOf(world);
        long now = before.At(world.Tick);
        ClockState after = TurnFrom(request, before with { Since = world.Tick, Time = now }, face);
        (FactSet day, FactSet part) = Clock.FindFacts(world, after.Time);
        ClockChanged change = new(world.Entity, HowOf(request), face.Read(now), face.Read(after.Time), after.Runs);
        return new()
        {
            Change = change,
            HasChanged = change.IsJump || before.Runs != after.Runs,
            State = after,
            Day = day,
            Part = part,
        };
    }

    protected internal sealed override bool CanBeReplaced(in ClockTurned outcome) => false;

    protected internal sealed override void Apply(in TRequest request, in ClockTurned outcome, OperationChanges changes)
    {
        if (outcome.HasChanged)
        {
            Clock.Apply(outcome.Change.World, outcome.State, outcome.Day, outcome.Part, changes);
        }
    }

    protected internal sealed override void Tell(in TRequest request, in ClockTurned outcome, OperationEvents events)
    {
        if (outcome.HasChanged)
        {
            WorldClock.Tell(outcome.Day, outcome.Part, events);
            events.Tell(outcome.Change);
        }
    }
}
