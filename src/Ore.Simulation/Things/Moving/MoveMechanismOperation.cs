// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things.Moving;

internal sealed class MoveMechanismOperation(Mechanisms mechanisms, StateKind<MechanismState> state) : Operation<MoveMechanism, MechanismSent>
{
    private readonly Mechanisms _mechanisms = mechanisms;
    private readonly StateKind<MechanismState> _state = state;

    protected internal override void Describe(in MoveMechanism request, OperationScope scope)
    {
        scope.AddTarget(request.Thing);
        scope.AllowChange(request.Thing, _state);
    }

    protected internal override Refusal? Check(in MoveMechanism request, WorldView world) =>
        !_mechanisms.TryGet(world, request.Thing, out Mechanism? mechanism, out _) ? Refusal.Mistake("it is no mechanism")
            : mechanism.IndexOf(request.Position) < 0 ? Refusal.Mistake("it has no position '{Subject}'", subject: request.Position)
            : null;

    protected internal override MechanismSent Resolve(in MoveMechanism request, OperationRolls rolls)
    {
        _mechanisms.TryGet(rolls.World, request.Thing, out Mechanism? mechanism, out MechanismState state);
        MechanismStatus status = Mechanisms.GetStatus(rolls.World, mechanism!, state);
        int wanted = mechanism!.IndexOf(request.Position);
        // Nobody knows who will stand in the way of one that is away, so it closes only once it is back. Its rule hears nothing until then.
        bool isAway = rolls.World.IsAway(request.Thing);
        bool leaves = wanted != state.To && (isAway
            ? !(state.IsOnTheWay && status.IsMoving) && !Mechanisms.WouldClose(rolls.World, request.Thing, status.To, request.Position)
                && !_mechanisms.IsGoalTaken(rolls.World, request.Thing, request.Position)
            : !state.IsOnTheWay && !_mechanisms.HasToWait(rolls.World, request.Thing, status.To, request.Position));
        return new(request.Thing, status.To, request.Position, leaves && !isAway)
        {
            State = leaves ? new(state.To, wanted, wanted, rolls.World.Tick, IsOnTheWay: true) : state with { Wanted = wanted },
            HasChanged = wanted != state.Wanted || leaves,
        };
    }

    protected internal override bool CanBeReplaced(in MechanismSent outcome) => false;

    protected internal override void Apply(in MoveMechanism request, in MechanismSent outcome, OperationChanges changes)
    {
        if (outcome.HasChanged)
        {
            changes.Set(outcome.Thing, _state, outcome.State);
        }
    }

    protected internal override void Tell(in MoveMechanism request, in MechanismSent outcome, OperationEvents events)
    {
        if (outcome.HasChanged)
        {
            events.Tell(outcome);
        }
        if (outcome.LeavesNow)
        {
            events.Tell(new MechanismMoved(outcome.Thing, outcome.From, outcome.To, HasArrived: false));
        }
    }
}
