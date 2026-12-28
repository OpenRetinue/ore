// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Trade;

/// <param name="Store">The store.</param>
/// <param name="Group">The group.</param>
/// <param name="Visitor">Who looked at it.</param>
/// <param name="Made">The goods that were to be made.</param>
internal readonly record struct FillStock(EntityId Store, DefinitionId Group, EntityId Visitor, IReadOnlyList<EntityId> Made)
{
    /// <summary>Whether its goods were there already.</summary>
    public bool IsVisit { get; init; }
}

/// <summary>Notes that a group has been drawn, after its goods were made, or only that somebody looked at it.</summary>
internal sealed class FillStockOperation(ListKind<DefinitionId> drawn) : Operation<FillStock, StockDrawn>
{
    private readonly ListKind<DefinitionId> _drawn = drawn;

    protected internal override void Describe(in FillStock request, OperationScope scope)
    {
        scope.AddTarget(request.Store);
        scope.AllowChange(request.Store, _drawn);
    }

    protected internal override StockDrawn Resolve(in FillStock request, OperationRolls rolls)
    {
        int lost = 0;
        for (int index = 0; index < request.Made.Count; index++)
        {
            lost += rolls.World.IsItem(request.Made[index]) ? 0 : 1;
        }
        return new(request.Store, request.Group, request.Visitor, lost) { IsNew = !request.IsVisit };
    }

    protected internal override bool CanBeReplaced(in StockDrawn outcome) => false;

    protected internal override void Apply(in FillStock request, in StockDrawn outcome, OperationChanges changes)
    {
        if (request.IsVisit)
        {
            return;
        }
        List<DefinitionId> groups = [];
        changes.World.GetList(request.Store, _drawn, groups);
        changes.SetList(request.Store, _drawn, [.. groups, request.Group]);
    }

    protected internal override void Tell(in FillStock request, in StockDrawn outcome, OperationEvents events) => events.Tell(outcome);
}
