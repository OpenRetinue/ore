// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Routines;

/// <summary>Somebody has come to where their routine has them, or is no longer there.</summary>
internal readonly record struct StandInPlace(EntityId Who, bool IsThere);

internal sealed class StandInPlaceOperation(FactDefinition inPlace) : Operation<StandInPlace, FactSet>
{
    private readonly FactDefinition _inPlace = inPlace;

    protected override void Describe(in StandInPlace request, OperationScope scope)
    {
        scope.AddTarget(request.Who);
        scope.AllowFacts(request.Who);
    }

    protected override FactSet Resolve(in StandInPlace request, OperationRolls rolls) =>
        new(_inPlace, request.Who, rolls.World.GetFact(_inPlace, request.Who), request.IsThere ? 1 : 0);

    protected override bool CanBeReplaced(in FactSet outcome) => false;

    protected override void Apply(in StandInPlace request, in FactSet outcome, OperationChanges changes)
    {
        if (outcome.HasChanged)
        {
            changes.SetFact(outcome);
        }
    }

    protected override void Tell(in StandInPlace request, in FactSet outcome, OperationEvents events)
    {
        if (outcome.HasChanged)
        {
            events.Tell(new FactChanged(outcome.Fact, outcome.Before, outcome.After, default));
        }
    }
}
