// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Facts;

internal sealed class SetFactOperation : Operation<SetFact, FactSet>
{
    protected internal override void Describe(in SetFact request, OperationScope scope)
    {
        scope.AddTarget(request.Of);
        scope.SetSource(request.Source);
        scope.AllowFacts(request.Of);
    }

    protected internal override Refusal? Check(in SetFact request, WorldView world) =>
        request.Fact.KeptBy is { } keeper
            ? Refusal.Mistake("'{Of}' is set only by {Subject}", subject: keeper, of: request.Fact.Id)
            : request.Adds && request.Fact.Type != FactType.Number
            ? Refusal.Mistake("'{Of}' is no number to add to", of: request.Fact.Id)
            : !request.Fact.Fits(request.GetAsked(world.GetFact(request.Fact, request.Of)))
                ? Refusal.Mistake("{Number} is no value for '{Of}'", number: request.Value, of: request.Fact.Id)
            : null;

    protected internal override FactSet Resolve(in SetFact request, OperationRolls rolls)
    {
        float before = rolls.World.GetFact(request.Fact, request.Of);
        return new(request.Fact, request.Of, before, request.GetAfter(before));
    }

    protected internal override bool CanBeReplaced(in FactSet outcome) => false;

    protected internal override void Apply(in SetFact request, in FactSet outcome, OperationChanges changes)
    {
        if (outcome.HasChanged)
        {
            changes.SetFact(outcome);
        }
    }

    protected internal override void Tell(in SetFact request, in FactSet outcome, OperationEvents events)
    {
        if (outcome.HasChanged)
        {
            events.Tell(new FactChanged(outcome.Fact, outcome.Before, outcome.After, request.Source));
        }
    }
}
