// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Attaches a rule.</summary>
internal sealed class AttachOperation : Operation<Attach, AttachOutcome>
{
    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in Attach request, OperationScope scope)
    {
        scope.AddTarget(request.Owner);
        scope.SetSource(request.Source ?? default);
        ClaimOperation.Describe(request.Claims, scope);
    }

    protected internal override Refusal? Check(in Attach request, WorldView world)
    {
        if (world.IsRule(request.Owner))
        {
            return Refusal.Mistake("a rule has no rules of its own");
        }
        return world.CheckAttach(request);
    }

    protected internal override AttachOutcome Resolve(in Attach request, OperationRolls rolls)
    {
        StackPlan? plan = rolls.World.PlanStack(request);
        return plan is null ? new(request.Use, AttachOutcomeKind.Attached)
            : plan.Renewed != default ? new(plan.Renewed, AttachOutcomeKind.Renewed) { Plan = plan }
            : new(request.Use, plan.Replaced.Count > 0 ? AttachOutcomeKind.Replaced : AttachOutcomeKind.Attached) { Plan = plan };
    }

    protected internal override bool CanBeReplaced(in AttachOutcome outcome) => false;

    protected internal override void Apply(in Attach request, in AttachOutcome outcome, OperationChanges changes) =>
        changes.Attach(request, outcome.Plan);

    // One that was renewed has heard of it already.
    protected internal override void Tell(in Attach request, in AttachOutcome outcome, OperationEvents events)
    {
        if (outcome.Kind != AttachOutcomeKind.Renewed)
        {
            events.TellAttached(outcome.Use);
        }
    }
}
