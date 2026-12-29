// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Amounts;

/// <summary>Asks somebody to pay with their amounts, all or nothing, such as one of the few pauses of a party. Without enough it is refused with
/// <see cref="ItemRefusals.NotEnough"/>. Ask it with <see cref="GameAmounts.Pay"/>.</summary>
/// <param name="Who">Who pays, with what they have themselves. For the gold of a party that is the party.</param>
/// <param name="Costs">What it costs, each amount once.</param>
public readonly record struct PayAmounts(EntityId Who, IReadOnlyList<AmountCost> Costs)
{
    /// <summary>Asks somebody to pay with one amount.</summary>
    /// <param name="who">Who pays.</param>
    /// <param name="amount">The amount.</param>
    /// <param name="by">How much, 0 or more.</param>
    public PayAmounts(EntityId who, Amount amount, double by)
        : this(who, [new(amount, by)])
    {
    }
}

/// <param name="Amount">An amount other than life.</param>
/// <param name="By">How much of it, 0 or more.</param>
public readonly record struct AmountCost(Amount Amount, double By);

internal sealed class PayAmountsOperation : Operation<PayAmounts, PayAmounts>
{
    public const string Name = "amounts:pay";

    protected internal override void Describe(in PayAmounts request, OperationScope scope)
    {
        scope.AddTarget(request.Who);
        scope.SetSource(request.Who);
        for (int index = 0; index < request.Costs.Count; index++)
        {
            scope.AllowChange(request.Who, request.Costs[index].Amount);
        }
    }

    protected internal override Refusal? Check(in PayAmounts request, WorldView world)
    {
        for (int index = 0; index < request.Costs.Count; index++)
        {
            (Amount amount, double by) = request.Costs[index];
            if (amount is Life)
            {
                return Refusal.Mistake("life is healed or harmed");
            }
            if (!(by >= 0 && double.IsFinite(by)))
            {
                return Refusal.Mistake("nobody can pay {Number} of '{Subject}'", subject: amount, number: by);
            }
            if (CheckThatEnough(world, request.Who, amount, by) is { } refusal)
            {
                return refusal;
            }
        }
        return null;
    }

    public static Refusal? CheckThatEnough(WorldView world, EntityId who, Amount amount, double least) =>
        !world.Has(who, amount) ? Refusal.With("it has no '{Subject}'", new("ore:no-amount"), subject: amount)
            : world.Get(who, amount) < least ? Refusal.With("they have not enough of '{Subject}'", kind: ItemRefusals.NotEnough, about: who, subject: amount)
            : null;

    protected internal override PayAmounts Resolve(in PayAmounts request, OperationRolls rolls) => request;

    protected internal override void Apply(in PayAmounts request, in PayAmounts outcome, OperationChanges changes)
    {
        for (int index = 0; index < outcome.Costs.Count; index++)
        {
            changes.Change(outcome.Who, outcome.Costs[index].Amount, -outcome.Costs[index].By);
        }
    }

    // AmountChanged is told by itself.
    protected internal override void Tell(in PayAmounts request, in PayAmounts outcome, OperationEvents events)
    {
    }
}
