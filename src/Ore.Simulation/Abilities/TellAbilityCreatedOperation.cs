// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

internal sealed class TellAbilityCreatedOperation : PlainOperation<AbilityCreated>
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

    protected internal override void Apply(in AbilityCreated request, in AbilityCreated outcome, OperationChanges changes)
    {
    }
}
