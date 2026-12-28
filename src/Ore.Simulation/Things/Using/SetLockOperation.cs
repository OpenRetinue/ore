// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things.Using;

internal sealed class SetLockOperation(Usables usables, StateKind<UsableState> state) : Operation<SetLock, LockSet>
{
    private readonly Usables _usables = usables;
    private readonly StateKind<UsableState> _state = state;

    protected internal override void Describe(in SetLock request, OperationScope scope)
    {
        scope.AddTarget(request.Thing);
        scope.AllowChange(request.Thing, _state);
    }

    protected internal override Refusal? Check(in SetLock request, WorldView world) =>
        Usables.Find(world, request.Thing) is null ? Usables.NotUsable : null;

    protected internal override LockSet Resolve(in SetLock request, OperationRolls rolls) =>
        new(request.Thing, request.IsLocked)
        {
            State = _usables.GetState(rolls.World, request.Thing) with { IsLocked = request.IsLocked },
        };

    protected internal override bool CanBeReplaced(in LockSet outcome) => false;

    protected internal override void Apply(in SetLock request, in LockSet outcome, OperationChanges changes) =>
        changes.Set(outcome.Thing, _state, outcome.State);

    protected internal override void Tell(in SetLock request, in LockSet outcome, OperationEvents events) => events.Tell(outcome);
}
