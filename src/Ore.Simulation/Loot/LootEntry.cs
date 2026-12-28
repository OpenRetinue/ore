// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Items.Modifiers;

namespace Ore.Simulation.Loot;

/// <summary>One of the things of which a <see cref="LootPool{TItem}"/> draws one: an item, another table, or nothing.</summary>
/// <typeparam name="TItem">The game's definitions of items.</typeparam>
public sealed record LootEntry<TItem>
    where TItem : class, IDefinition
{
    /// <param name="item">The item, or null.</param>
    /// <param name="table">A table to draw from instead, or null.</param>
    /// <param name="amount">How many of the item, or null for one.</param>
    /// <param name="weight">How likely it is beside the others: 2 is twice as likely as 1, and 0 or less is never. Null is 1.</param>
    /// <param name="level">The item level of the item, read from whoever holds the table when it is drawn, or null for an item without one.</param>
    /// <param name="rarity">The rarities that the item can have, each with its weight, or null to draw it among all for the level.</param>
    /// <param name="piles">In how many piles of about the same size the amount comes, or null for as few as can be.</param>
    /// <param name="fits">Groups of marks, in place of an item or a table: one of the items that can be found as loot and have a mark of each group.</param>
    /// <param name="levels">The levels of which such an item has to have one, or null for any.</param>
    /// <param name="orNearest">What counts if no item has one of them, or null for <see cref="NearestLevels.Below"/>.</param>
    /// <param name="endless">Whether a store never runs out of it: for each that leaves it there is a new one. Only a table of a store has such an entry.</param>
    /// <param name="modifiers">Modifiers that the item always has, beside those of its definition, each with what its rolls are here. Null for none.</param>
    /// <param name="when">When it counts, or null for always. While it does not hold the pool draws as if the entry were not there.</param>
    /// <exception cref="ArgumentException">There is an item and a table, an amount or a level without an item, a rarity or modifiers without a level, or piles without an amount or of items
    /// that have a level.</exception>
    public LootEntry(
        DefinitionReference<TItem>? item = null,
        DefinitionReference<LootTable<TItem>>? table = null,
        LootAmount? amount = null,
        Formula? weight = null,
        Formula? level = null,
        IReadOnlyDictionary<string, double>? rarity = null,
        LootAmount? piles = null,
        IReadOnlyList<IReadOnlyList<DefinitionId>>? fits = null,
        LootAmount? levels = null,
        NearestLevels? orNearest = null,
        bool endless = false,
        Condition? when = null,
        OrderedDictionary<string, IReadOnlyDictionary<string, ModifierRoll>>? modifiers = null)
    {
        if (endless && item is null && fits is null)
        {
            throw new ArgumentException("Only an item is endless.", nameof(endless));
        }
        if (fits is not null && (item is not null || table is not null))
        {
            throw new ArgumentException("An entry is an item, a table or what an item has to be, and only one of these.", nameof(fits));
        }
        if (fits is null && (levels is not null || orNearest is not null))
        {
            throw new ArgumentException("Only an entry with 'fits' has 'levels' and 'orNearest'.", nameof(levels));
        }
        if (level is not null && item is null && fits is null)
        {
            throw new ArgumentException("Only an item has a level.", nameof(level));
        }
        if (rarity is not null && level is null && levels is null)
        {
            throw new ArgumentException("A rarity needs the level of the item too.", nameof(rarity));
        }
        if (modifiers is not null && level is null && levels is null)
        {
            throw new ArgumentException("Modifiers need the level of the item too.", nameof(modifiers));
        }
        if (item is not null && table is not null)
        {
            throw new ArgumentException("An entry is an item or a table, and not both.", nameof(table));
        }
        if (amount is not null && item is null && fits is null)
        {
            throw new ArgumentException("Only an item has an amount. To draw from a table several times, use the times of the pool.", nameof(amount));
        }
        if (piles is not null && (amount is null || level is not null || levels is not null))
        {
            throw new ArgumentException("Piles need an amount, and an item with a level is always one by itself.", nameof(piles));
        }
        (Item, Table, Amount, Weight, Level, Rarity, Piles) = (item, table, amount, weight, level, rarity, piles);
        (Fits, Levels, OrNearest, Endless, When, Modifiers) = (fits, levels, orNearest, endless, when, modifiers);
    }

    /// <summary>The item, or null for a <see cref="Table"/>, for what <see cref="Fits"/> says, or for nothing.</summary>
    public DefinitionReference<TItem>? Item { get; }

    /// <summary>The table that is drawn from instead, or null.</summary>
    public DefinitionReference<LootTable<TItem>>? Table { get; }

    /// <summary>How many of the item, or null for one.</summary>
    public LootAmount? Amount { get; }

    /// <summary>How likely it is beside the others, or null for 1. With 0 or less it is never drawn.</summary>
    public Formula? Weight { get; }

    /// <summary>The item level, read from whoever holds the table when it is drawn, or null for an item without one.</summary>
    public Formula? Level { get; }

    /// <summary>The rarities that the item can have, each with its weight, or null for all that the level allows.</summary>
    public IReadOnlyDictionary<string, double>? Rarity { get; }

    /// <summary>In how many piles the amount comes, or null for as few as can be.</summary>
    public LootAmount? Piles { get; }

    /// <summary>Groups of marks of which the item has to have one each, in place of an <see cref="Item"/> or a <see cref="Table"/>, or null.</summary>
    public IReadOnlyList<IReadOnlyList<DefinitionId>>? Fits { get; }

    /// <summary>The levels of which an item found by <see cref="Fits"/> has to have one, or null for any.</summary>
    public LootAmount? Levels { get; }

    /// <summary>What counts if no item has one of the <see cref="Levels"/>, or null for <see cref="NearestLevels.Below"/>.</summary>
    public NearestLevels? OrNearest { get; }

    /// <summary>Whether a store never runs out of it.</summary>
    public bool Endless { get; }

    /// <summary>When it counts, or null for always.</summary>
    public Condition? When { get; }

    /// <summary>Modifiers that the item always has, as <see cref="ItemMaking.Modifiers"/>. One that the definition of the item names too is as it is here.</summary>
    public OrderedDictionary<string, IReadOnlyDictionary<string, ModifierRoll>>? Modifiers { get; }

    internal LootChoice<TItem>? Choice { get; set; }
}
