// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>A blow of a swing after the first is due.</summary>
/// <param name="Told">What is told of it.</param>
/// <param name="Definition">The ability.</param>
internal readonly record struct NextBlow(AbilityNextBlow Told, AbilityDefinition Definition);

/// <param name="Target">What it goes to, which is whoever has stepped in for the target.</param>
/// <param name="Intercepted">Who has stepped in, or null for nobody.</param>
internal readonly record struct NextBlowAimed(AbilityTarget Target, Intercepted? Intercepted);

/// <summary>Tells the blow and finds whom it goes to. The strikes follow in the answer.</summary>
internal sealed class NextBlowOperation(Abilities abilities) : Operation<NextBlow, NextBlowAimed>
{
    private readonly Abilities _abilities = abilities;

    protected internal override void Describe(in NextBlow request, OperationScope scope)
    {
        scope.SetSource(request.Told.User);
        scope.AddTarget(request.Told.Target.Who != default ? request.Told.Target.Who : request.Told.User);
    }

    protected internal override NextBlowAimed Resolve(in NextBlow request, OperationRolls rolls) =>
        request.Told.Missed is null && _abilities.PlanOf(request.Definition).StrikesTargetInHand && _abilities.AskWhoStepsIn(request.Told.User, request.Definition, request.Told.Target.Who, rolls) is { } by
            ? new(new AbilityTarget(by.Guard), by) : new(request.Told.Target, null);

    protected internal override bool CanBeReplaced(in NextBlowAimed outcome) => false;

    protected internal override void Apply(in NextBlow request, in NextBlowAimed outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in NextBlow request, in NextBlowAimed outcome, OperationEvents events)
    {
        events.Tell(request.Told);
        if (outcome.Intercepted is { } told)
        {
            events.TellIntercepted(told);
        }
    }
}
