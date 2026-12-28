// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items.Modifiers;

namespace Ore.Simulation.Loot;

/// <summary>Something that was drawn. Whether an amount is so many items, one pile or money is up to the game. Its rarity and modifiers
/// are rolled only when it is made, so drawing to see what a table gives rolls nothing.</summary>
public readonly record struct LootDrop<TItem>(TItem Item, int Amount)
    where TItem : class, IDefinition
{
    /// <summary>Its item level, from <see cref="LootEntry{TItem}.Level"/>, or null.</summary>
    public int? Level { get; init; }

    /// <summary>In how many piles the amount comes, from <see cref="LootEntry{TItem}.Piles"/>, or null.</summary>
    public int? Piles { get; init; }

    /// <summary>The rarity that was drawn with the item, for an entry with <see cref="LootEntry{TItem}.Fits"/>, or the default if its level allows none. Null if it is
    /// drawn when the item is made.</summary>
    public DefinitionId? DrawnRarity { get; init; }

    /// <summary>Whether it is noted as found already, for an item that is found only once.</summary>
    internal bool IsNoted { get; init; }

    /// <summary>Whether a store never runs out of it, from <see cref="LootEntry{TItem}.Endless"/>.</summary>
    public bool IsEndless { get; init; }

    /// <inheritdoc cref="LootEntry{TItem}.Rarity"/>
    public IReadOnlyDictionary<string, double>? Rarity { get; init; }

    /// <inheritdoc cref="LootEntry{TItem}.Modifiers"/>
    public OrderedDictionary<string, IReadOnlyDictionary<string, ModifierRoll>>? Modifiers { get; init; }
}
