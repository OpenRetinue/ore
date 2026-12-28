// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Trade;

/// <summary>A group of a store is to be drawn anew by whoever looks at it next.</summary>
/// <param name="Store">The store.</param>
/// <param name="Group">The group.</param>
internal readonly record struct StockForgotten(EntityId Store, DefinitionId Group)
{
    /// <summary>Whether its goods are replaced now, and not only once somebody looks.</summary>
    public bool IsReplaced { get; init; }
}

/// <summary>Notes that a group is not drawn any more. Its goods stay until it is.</summary>
internal sealed class ForgetStockOperation(ListKind<DefinitionId> drawn) : Operation<StockForgotten, StockForgotten>
{
    private readonly ListKind<DefinitionId> _drawn = drawn;

    protected internal override void Describe(in StockForgotten request, OperationScope scope)
    {
        scope.AddTarget(request.Store);
        scope.AllowChange(request.Store, _drawn);
    }

    protected internal override StockForgotten Resolve(in StockForgotten request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in StockForgotten outcome) => false;

    protected internal override void Apply(in StockForgotten request, in StockForgotten outcome, OperationChanges changes)
    {
        List<DefinitionId> groups = [];
        changes.World.GetList(request.Store, _drawn, groups);
        groups.Remove(request.Group);
        changes.SetList(request.Store, _drawn, [.. groups]);
    }

    protected internal override void Tell(in StockForgotten request, in StockForgotten outcome, OperationEvents events) => events.Tell(outcome);
}
