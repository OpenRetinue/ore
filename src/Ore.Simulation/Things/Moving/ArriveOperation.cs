// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things.Moving;

internal sealed class ArriveOperation(Mechanisms mechanisms, StateKind<MechanismState> state) : Operation<MechanismMoved, MechanismMoved>
{
    private readonly Mechanisms _mechanisms = mechanisms;
    private readonly StateKind<MechanismState> _state = state;

    protected internal override void Describe(in MechanismMoved request, OperationScope scope)
    {
        scope.AddTarget(request.Thing);
        scope.AllowChange(request.Thing, _state);
    }

    protected internal override MechanismMoved Resolve(in MechanismMoved request, OperationRolls rolls)
    {
        _mechanisms.TryGet(rolls.World, request.Thing, out _, out MechanismState state);
        return request with { State = state with { IsOnTheWay = false } };
    }

    protected internal override bool CanBeReplaced(in MechanismMoved outcome) => false;

    protected internal override void Apply(in MechanismMoved request, in MechanismMoved outcome, OperationChanges changes) =>
        changes.Set(outcome.Thing, _state, outcome.State);

    protected internal override void Tell(in MechanismMoved request, in MechanismMoved outcome, OperationEvents events) => events.Tell(outcome);
}
