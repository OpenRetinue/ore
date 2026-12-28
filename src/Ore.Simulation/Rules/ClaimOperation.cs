// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

internal readonly record struct ClaimRequest(EntityId Rule, ClaimSet Claims);

/// <summary>Claims all that a rule asks for, or nothing.</summary>
internal sealed class ClaimOperation : Operation<ClaimRequest, Claimed>
{
    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in ClaimRequest request, OperationScope scope) => Describe(request.Claims, scope);

    public static void Describe(ClaimSet claims, OperationScope scope)
    {
        foreach (Claim claim in claims)
        {
            scope.AllowChange(claim.Target, claim.Kind.Target);
        }
    }

    protected internal override Refusal? Check(in ClaimRequest request, WorldView world) => world.CheckClaims(request);

    protected internal override Claimed Resolve(in ClaimRequest request, OperationRolls rolls) => default;

    protected internal override bool CanBeReplaced(in Claimed outcome) => false;

    protected internal override void Apply(in ClaimRequest request, in Claimed outcome, OperationChanges changes) =>
        changes.Claim(request);

    // The runner tells what changed, as it does when a rule ends or sleeps.
    protected internal override void Tell(in ClaimRequest request, in Claimed outcome, OperationEvents events)
    {
    }
}
