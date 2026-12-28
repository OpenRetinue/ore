// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things.Using;

internal sealed class UseThingOperation(Usables usables, StateKind<UsableState> state) : Operation<UseThing, Used>
{
    private readonly Usables _usables = usables;
    private readonly StateKind<UsableState> _state = state;

    protected internal override void Describe(in UseThing request, OperationScope scope)
    {
        scope.AddTarget(request.Thing);
        scope.SetSource(request.User);
        scope.AllowChange(request.Thing, _state);
    }

    protected internal override Refusal? Check(in UseThing request, WorldView world) =>
        _usables.CheckForGood(world, request.Thing, request.Position) ?? _usables.CheckNow(world, request);

    protected internal override Used Resolve(in UseThing request, OperationRolls rolls) =>
        new(request.User, request.Thing, request.Position, _usables.GetState(rolls.World, request.Thing).TimesUsed + 1)
        {
            Taken = _usables.FindTaken(rolls.World, request),
        };

    protected internal override bool CanBeReplaced(in Used outcome) => false;

    protected internal override void Apply(in UseThing request, in Used outcome, OperationChanges changes)
    {
        changes.Set(outcome.Thing, _state, new(IsLocked: false, outcome.Times));
        changes.Take(outcome.Taken);
    }

    protected internal override void Tell(in UseThing request, in Used outcome, OperationEvents events)
    {
        events.Tell(outcome);
        events.TellTaken(outcome.Taken, request.User, Usables.UseCause);
    }
}
