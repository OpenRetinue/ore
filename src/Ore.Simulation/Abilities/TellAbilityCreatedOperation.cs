// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

internal sealed class TellAbilityCreatedOperation : Operation<AbilityCreated, AbilityCreated>
{
    protected internal override void Describe(in AbilityCreated request, OperationScope scope)
    {
        scope.AddTarget(request.Created);
        if (request.Group != default)
        {
            scope.AddTarget(request.Group);
        }
        scope.SetSource(request.User);
    }

    protected internal override AbilityCreated Resolve(in AbilityCreated request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in AbilityCreated outcome) => false;

    protected internal override void Apply(in AbilityCreated request, in AbilityCreated outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in AbilityCreated request, in AbilityCreated outcome, OperationEvents events) => events.Tell(outcome);
}
