// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Amounts;

internal readonly record struct FillAmount(EntityId Who, Amount Amount, EntityId Source);

/// <summary>Makes an amount other than life full. No rule is asked, as none is when life is set.</summary>
internal sealed class FillAmountOperation : Operation<FillAmount, double>
{
    protected internal override void Describe(in FillAmount request, OperationScope scope)
    {
        scope.AddTarget(request.Who);
        scope.SetSource(request.Source);
        scope.AllowChange(request.Who, request.Amount);
    }

    protected internal override Refusal? Check(in FillAmount request, WorldView world) =>
        !world.Has(request.Who, request.Amount) ? Refusal.Mistake("they have no '{Subject}'", subject: request.Amount) : null;

    protected internal override double Resolve(in FillAmount request, OperationRolls rolls) =>
        rolls.World.GetMaximum(request.Who, request.Amount) - rolls.World.Get(request.Who, request.Amount);

    protected internal override void Apply(in FillAmount request, in double outcome, OperationChanges changes)
    {
        if (outcome > 0)
        {
            changes.Change(request.Who, request.Amount, outcome);
        }
    }

    // AmountChanged is told by itself.
    protected internal override void Tell(in FillAmount request, in double outcome, OperationEvents events)
    {
    }
}
