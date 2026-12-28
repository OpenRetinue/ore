// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Tells that somebody begins with an ability, and counts it.</summary>
internal sealed class AbilityStartedOperation(StateKind<int> begun) : Operation<AbilityStarted, AbilityStarted>
{
    private readonly StateKind<int> _begun = begun;

    protected internal override void Describe(in AbilityStarted request, OperationScope scope)
    {
        scope.AddTarget(request.User);
        scope.AllowChange(request.User, _begun);
    }

    protected internal override AbilityStarted Resolve(in AbilityStarted request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in AbilityStarted outcome) => false;

    protected internal override void Apply(in AbilityStarted request, in AbilityStarted outcome, OperationChanges changes) =>
        changes.Set(request.User, _begun, ((changes.World.TryGet(request.User, _begun, out int count) ? count : 0) + 1) & int.MaxValue);

    protected internal override void Tell(in AbilityStarted request, in AbilityStarted outcome, OperationEvents events) => events.Tell(outcome);
}
