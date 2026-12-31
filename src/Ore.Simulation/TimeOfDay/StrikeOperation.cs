// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.TimeOfDay;

/// <summary>Tells what was due since the last time.</summary>
internal readonly record struct StrikeDue(EntityId World);

/// <param name="World">The entity of the world.</param>
/// <param name="State">The clock after it.</param>
/// <param name="Day">How the day changes.</param>
/// <param name="Part">How the part of the day changes.</param>
/// <param name="Face">Has the hours.</param>
/// <param name="First">The first hour that strikes, as <see cref="ClockFace.Take"/> says.</param>
/// <param name="Count">How many hours strike.</param>
internal readonly record struct DueStruck(EntityId World, ClockState State, FactSet Day, FactSet Part, ClockFace Face, int First, int Count);

[NoAllocation]
internal sealed class StrikeOperation(WorldClock clock) : Operation<StrikeDue, DueStruck>
{
    // Of those who wait for hours after a jump, about so many have their turn in one step.
    private const int MostWaiting = 32;

    private readonly WorldClock _clock = clock;

    protected internal override void Describe(in StrikeDue request, OperationScope scope) => _clock.Describe(request.World, scope);

    protected internal override DueStruck Resolve(in StrikeDue request, OperationRolls rolls)
    {
        WorldView world = rolls.World;
        ClockState state = _clock.StateOf(world);
        long now = state.At(world.Tick);
        ClockFace face = _clock.FaceOf(world);
        long struck = face.Take(state.Struck, now, MostWaiting, out int first, out int count);
        (FactSet day, FactSet part) = _clock.FindFacts(world, now);
        return new(request.World, state with { Struck = struck }, day, part, face, first, count);
    }

    protected internal override bool CanBeReplaced(in DueStruck outcome) => false;

    protected internal override void Apply(in StrikeDue request, in DueStruck outcome, OperationChanges changes) =>
        _clock.Apply(outcome.World, outcome.State, outcome.Day, outcome.Part, changes);

    protected internal override void Tell(in StrikeDue request, in DueStruck outcome, OperationEvents events)
    {
        WorldClock.Tell(outcome.Day, outcome.Part, events);
        ClockFace.Strike[] strikes = outcome.Face.Strikes;
        for (int step = 0; step < outcome.Count; step++)
        {
            events.Tell(new HourStruck(outcome.World, strikes[(outcome.First + step) % strikes.Length].Hour));
        }
        events.Tell(outcome);
    }
}
