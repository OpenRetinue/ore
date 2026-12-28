// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>What each item of a definition is made with, however it is created, such as a named sword with two properties of its own. The item keeps it as if it had been drawn,
/// as <see cref="MadeItem"/>. What is left out here comes from the draw of a loot table.</summary>
public sealed record ItemMaking
{
    /// <summary>Its item level, or null for that of the draw. Where nothing is drawn, null is the lowest of <see cref="Definitions.ItemLoot.Levels"/>, and at least 1.</summary>
    public int? Level { get; init; }

    /// <summary>Its rarity, also for the tables that find it as loot, or null for that of <see cref="Definitions.ItemLoot.Rarity"/>, or else one that is drawn.</summary>
    public DefinitionId? Rarity { get; init; }

    /// <summary>The modifiers that it always has, by their ids, each with what its rolls are here. One that is left out is rolled as the modifier says. They ignore weight, levels,
    /// marks and rarities of the modifier, and what the rarity draws comes on top.</summary>
    public OrderedDictionary<string, IReadOnlyDictionary<string, ModifierRoll>> Modifiers { get; init; } = [];
}
