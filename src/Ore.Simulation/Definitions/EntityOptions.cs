// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Loot;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>What <see cref="EntityRules.AddEntities"/> needs to know of the game.</summary>
public sealed record EntityOptions
{
    /// <summary>The folder of the definitions.</summary>
    public string Folder { get; init; } = "entities";

    /// <summary>The folder of the tables of what they hold, which may be empty.</summary>
    public string LootFolder { get; init; } = "loot";

    /// <summary>The states that a new entity has from the start, made from the members that the game has added. Without it there are none.
    /// Several threads ask it at once while content is checked.</summary>
    public Func<EntityDefinition, IEnumerable<StateValue>>? GetStates { get; init; }

    /// <summary>The values for the formulas of a <see cref="LootTable{TItem}"/> that somebody holds. Without it they can read the facts of
    /// the world, and what is said of their owner, who is whoever holds it.</summary>
    public Func<WorldView, EntityId, IFormulaScope>? GetLootScope { get; init; }

    /// <summary>How far from a place somebody may appear whom <c>spawn</c> creates there, in metres, if the place itself is taken.</summary>
    public float SpawnWithin { get; init; } = 5;
}
