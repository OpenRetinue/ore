// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Trade;

/// <summary>Notes what was paid for an item.</summary>
/// <param name="Item">The item, or the pile that it went into.</param>
/// <param name="Count">How many of it were traded.</param>
/// <param name="For">What was paid for each.</param>
internal readonly record struct RememberTrade(EntityId Item, int Count, TradedPart[] For);

internal sealed class RememberTradeOperation(ListKind<TradedPart> traded) : Operation<RememberTrade, RememberTrade>
{
    private readonly ListKind<TradedPart> _traded = traded;

    protected internal override void Describe(in RememberTrade request, OperationScope scope)
    {
        scope.AddTarget(request.Item);
        scope.AllowChange(request.Item, _traded);
    }

    // Others in the pile are not told apart from those that were traded.
    protected internal override RememberTrade Resolve(in RememberTrade request, OperationRolls rolls)
    {
        if (rolls.World.GetCount(request.Item) <= request.Count)
        {
            return request;
        }
        List<TradedPart> before = [];
        rolls.World.GetList(request.Item, _traded, before);
        return request with { For = [.. TradeMemory.LowerOf(before, request.For)] };
    }

    protected internal override bool CanBeReplaced(in RememberTrade outcome) => false;

    protected internal override void Apply(in RememberTrade request, in RememberTrade outcome, OperationChanges changes) => changes.SetList(request.Item, _traded, outcome.For);

    protected internal override void Tell(in RememberTrade request, in RememberTrade outcome, OperationEvents events) => events.Tell(outcome);
}
