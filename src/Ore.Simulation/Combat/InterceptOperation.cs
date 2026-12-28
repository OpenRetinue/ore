// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <param name="Told">What happened, or null if nobody stepped in.</param>
internal readonly record struct InterceptOutcome(Intercepted? Told);

/// <summary>Asks the rules of somebody whom a shot touches whether another takes it.</summary>
internal sealed class InterceptOperation : Operation<ArrivingAttack, InterceptOutcome>
{
    protected internal override void Describe(in ArrivingAttack request, OperationScope scope)
    {
        scope.AddTarget(request.Projectile);
        scope.AddTarget(request.Target);
        scope.SetSource(request.Attacker);
    }

    protected internal override InterceptOutcome Resolve(in ArrivingAttack request, OperationRolls rolls) => new(rolls.AskToIntercept(request));

    protected internal override bool CanBeReplaced(in InterceptOutcome outcome) => false;

    protected internal override void Apply(in ArrivingAttack request, in InterceptOutcome outcome, OperationChanges changes)
    {
        if (outcome.Told is { } told)
        {
            changes.NoteIntercepted(told);
        }
    }

    protected internal override void Tell(in ArrivingAttack request, in InterceptOutcome outcome, OperationEvents events)
    {
        if (outcome.Told is { } told)
        {
            events.TellIntercepted(told);
        }
    }
}
