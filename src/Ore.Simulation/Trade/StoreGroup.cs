// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Loot;

namespace Ore.Simulation.Trade;

/// <summary>A part of what a store has, such as the blades of a smith. It has a table, or takes something, or both.</summary>
public sealed record StoreGroup
{
    /// <summary>What it is filled from when somebody first looks at it, see <see cref="DrawStock"/>. The formulas of the table read the store without a role, and
    /// who looks as <c>visitor</c>.</summary>
    public DefinitionReference<LootTable<EntityDefinition>>? Table { get; init; }

    /// <summary>How many seconds after the last visit it is filled anew, or null for never. A visit is a <see cref="DrawStock"/>. What was drawn before and is still there goes
    /// then, and what visitors have sold stays.</summary>
    public float? Restocks { get; init; }

    /// <summary>The ids or marks of the other items of the store that belong to it, such as those that visitors have sold. The first group that takes an item has it.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<DefinitionReference<ItemName>>))]
    public IReadOnlyList<DefinitionReference<ItemName>> Takes { get; init; } = [];

    /// <summary>Whether it has every item that no group takes. One group of a store can.</summary>
    public bool TakesRest { get; init; }
}
