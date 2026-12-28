// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>Somebody came to use a thing and could not, such as since it is locked.</summary>
/// <param name="User">Who tried.</param>
/// <param name="Thing">The thing.</param>
/// <param name="Why">Why not. For a need its <see cref="Refusal.Kind"/> is the reason that the content names.</param>
public readonly record struct UseRefused(EntityId User, EntityId Thing, Refusal Why);

internal sealed class RefuseUseOperation : Operation<UseRefused, UseRefused>
{
    protected internal override void Describe(in UseRefused request, OperationScope scope)
    {
        scope.AddTarget(request.Thing);
        scope.SetSource(request.User);
    }

    protected internal override UseRefused Resolve(in UseRefused request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in UseRefused outcome) => false;

    protected internal override void Apply(in UseRefused request, in UseRefused outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in UseRefused request, in UseRefused outcome, OperationEvents events) => events.Tell(outcome);
}
