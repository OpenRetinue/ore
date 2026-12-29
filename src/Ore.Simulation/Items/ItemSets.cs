// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>The item sets of the content, such as for a tooltip that says "2 of 5 worn".</summary>
public sealed class ItemSets : IItemSets
{
    private readonly DefinitionCatalog<ItemSetDefinition> _catalog;
    private readonly Func<EntityDefinitions?> _getDefinitions;
    private readonly FlagKind _carries;
    private readonly Lazy<Dictionary<DefinitionId, ItemSetStep>> _steps;
    private readonly Lazy<Dictionary<DefinitionId, IReadOnlyList<ItemSetPiece>>> _pieces;

    internal ItemSets(DefinitionCatalog<ItemSetDefinition> catalog, Func<EntityDefinitions?> getDefinitions, FlagKind carries)
    {
        (_catalog, _getDefinitions, _carries) = (catalog, getDefinitions, carries);
        _steps = new(() => catalog.All.SelectMany(static set => set.Steps.Select((step, index) => (Id: IdOf(set, index), Step: step))).ToDictionary(static one => one.Id, static one => one.Step));
        _pieces = new(() => (getDefinitions()?.All ?? []).Where(static item => item is { ItemSet: not null, IsItem: true, Takes.Count: > 0 })
            .GroupBy(static item => item.ItemSet!.Id).ToDictionary(static set => set.Key, ListPieces));
    }

    /// <summary>The sets, by their ids. They are known once the game is built.</summary>
    public IReadOnlyList<ItemSetDefinition> All => _catalog.All;

    /// <summary>The set with an id, or null if there is none.</summary>
    public ItemSetDefinition? Find(DefinitionId id) => _catalog.TryGet(id, out ItemSetDefinition? found) ? found : null;

    /// <summary>The pieces of a set in the order of their names, each with the items that are it. Only items that somebody can wear are among them.</summary>
    public IReadOnlyList<ItemSetPiece> GetPieces(DefinitionId set) => _pieces.Value.GetValueOrDefault(set) ?? [];

    /// <summary>How many different pieces of a set somebody wears, also while a question is answered as if something was otherwise. A piece counts if
    /// <see cref="WorldView.FindWorn"/> finds it, so also in a set of weapons that is not chosen, and if its needs fail. Two items that are the same <see cref="ItemSetPiece"/> count once.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="wearer">Who wears them.</param>
    /// <param name="set">The set.</param>
    /// <returns>The number, which is 0 for somebody who wears none.</returns>
    public static int CountWorn(WorldView world, EntityId wearer, DefinitionId set)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.CountPieces(wearer, set);
    }

    /// <summary>The rules of all steps of the set of an item, which each piece carries, with a name for the step that gives each. Which of them act, the world finds out.</summary>
    /// <param name="item">The item. There are none if it belongs to no set.</param>
    public static IReadOnlyList<(DefinitionId Giver, RuleParameters Rule)> GetGiven(EntityDefinition item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.ItemSet?.Definition is not { } set ? []
            : [.. set.Steps.SelectMany((step, index) => step.Gives.Values.Select(rule => (IdOf(set, index), rule)))];
    }

    private static IReadOnlyList<ItemSetPiece> ListPieces(IEnumerable<EntityDefinition> items) =>
        [.. items.GroupBy(PieceOf).Select(static piece => new ItemSetPiece(piece.Key, [.. piece])).OrderBy(static piece => piece.Name.Value, StringComparer.OrdinalIgnoreCase)];

    private static DefinitionId PieceOf(EntityDefinition item) => item.SetPiece ?? item.Id;

    private static DefinitionId IdOf(ItemSetDefinition set, int step) => new($"{set.Id}/{step}");

    FlagKind IItemSets.Carries => _carries;

    bool IItemSets.HasAny => _catalog.All.Count > 0;

    bool IItemSets.TryGetPiece(WorldView world, EntityId item, out DefinitionId set, out DefinitionId piece)
    {
        (set, piece) = _getDefinitions()?.TryGet(world, item, out EntityDefinition? definition) == true && definition.ItemSet is { } its ? (its.Id, PieceOf(definition)) : default;
        return set != default;
    }

    bool IItemSets.IsStep(DefinitionId giver) => _steps.Value.ContainsKey(giver);

    bool IItemSets.Counts(DefinitionId step, int pieces) => _steps.Value.TryGetValue(step, out ItemSetStep? found) && found.Pieces.Contains(pieces);
}
