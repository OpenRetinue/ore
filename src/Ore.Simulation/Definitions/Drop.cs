// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Loot;

namespace Ore.Simulation.Definitions;

/// <summary>Something that lies beside an entity once it has died: an item, or what is drawn from a table then.</summary>
public sealed record Drop
{
    /// <param name="item">The item, or null.</param>
    /// <param name="table">A table to draw from instead, or null. Its formulas can read the <see cref="Killer"/>.</param>
    /// <param name="amount">How many of the item.</param>
    /// <exception cref="ArgumentException">There is not one of the two, or an amount that does not fit it.</exception>
    public Drop(DefinitionReference<EntityDefinition>? item = null, DefinitionReference<LootTable<EntityDefinition>>? table = null, int amount = 1)
    {
        if (item is null == table is null)
        {
            throw new ArgumentException("What is dropped is either an item or a table.", nameof(table));
        }
        if (amount < 1 || (amount > 1 && table is not null))
        {
            throw new ArgumentException("Only an item has an amount, from 1 on.", nameof(amount));
        }
        (Item, Table, Amount) = (item, table, amount);
    }

    /// <summary>The role of whoever killed, or for whom the command <c>drop_loot</c> is given, in the formulas of a table that is dropped.</summary>
    public const string Killer = "killer";

    /// <summary>The item, or null for a table.</summary>
    public DefinitionReference<EntityDefinition>? Item { get; }

    /// <summary>The table, or null for an item.</summary>
    public DefinitionReference<LootTable<EntityDefinition>>? Table { get; }

    /// <summary>How many of the item.</summary>
    public int Amount { get; }
}
