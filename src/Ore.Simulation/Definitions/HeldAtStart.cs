// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Simulation.Loot;

namespace Ore.Simulation.Definitions;

/// <summary>Something that an entity holds from the start: an item, or what is drawn from a table.</summary>
public sealed record HeldAtStart
{
    /// <param name="item">The item, or null.</param>
    /// <param name="table">A table to draw from instead, or null.</param>
    /// <param name="amount">How many of the item.</param>
    /// <param name="worn">Whether it is worn, in the first slots that are free for it.</param>
    /// <param name="slots">The names of the slots in which it is worn. For an item that takes several, one of them is enough.</param>
    /// <exception cref="ArgumentException">There is not one of the two, or an amount or slots that do not fit it.</exception>
    public HeldAtStart(
        DefinitionReference<EntityDefinition>? item = null,
        DefinitionReference<LootTable<EntityDefinition>>? table = null,
        int amount = 1,
        bool worn = false,
        IReadOnlyList<string>? slots = null)
    {
        if (item is null == table is null)
        {
            throw new ArgumentException("What is held is either an item or a table.", nameof(table));
        }
        bool isWorn = worn || slots is { Count: > 0 };
        if (amount < 1 || (amount > 1 && table is not null) || (table is not null && isWorn))
        {
            throw new ArgumentException("Only an item has an amount from 1 on or is worn.", nameof(amount));
        }
        (Item, Table, Amount, Worn, Slots) = (item, table, amount, isWorn, slots ?? []);
    }

    /// <summary>The item, or null if it is drawn from <see cref="Table"/>.</summary>
    public DefinitionReference<EntityDefinition>? Item { get; }

    /// <summary>The table from which it is drawn as the entity is made, or null if it is an <see cref="Item"/>.</summary>
    public DefinitionReference<LootTable<EntityDefinition>>? Table { get; }

    /// <summary>How many of the item, at least 1. It is 1 for a table.</summary>
    public int Amount { get; }

    /// <summary>Whether it is worn, in <see cref="Slots"/> or where it fits.</summary>
    public bool Worn { get; }

    /// <summary>The names of the slots in which it is worn. It is empty if it is not worn, or is worn where it fits.</summary>
    [JsonConverter(typeof(SlotListJsonConverter))]
    public IReadOnlyList<string> Slots { get; }
}
