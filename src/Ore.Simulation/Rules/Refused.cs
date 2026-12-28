// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>What <see cref="RuleContext.Refused"/> asks for, which never happens.</summary>
/// <param name="Why">Why not.</param>
public readonly record struct Refused(Refusal Why);

internal sealed class RefusedOperation : Operation<Refused, Refused>
{
    protected internal override void Describe(in Refused request, OperationScope scope)
    {
    }

    protected internal override Refusal? Check(in Refused request, WorldView world) => request.Why;

    protected internal override Refused Resolve(in Refused request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in Refused outcome) => false;

    protected internal override void Apply(in Refused request, in Refused outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in Refused request, in Refused outcome, OperationEvents events)
    {
    }
}
