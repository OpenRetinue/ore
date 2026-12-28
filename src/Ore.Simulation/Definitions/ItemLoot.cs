// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items.Modifiers;

namespace Ore.Simulation.Definitions;

/// <summary>How an item is found by the entries of loot tables that say what an item has to be.</summary>
public sealed record ItemLoot
{
    /// <summary>The item levels at which it is found.</summary>
    public LevelRange Levels { get; init; } = LevelRange.Any;

    /// <summary>How likely it is against the others that fit. 0 is never found.</summary>
    public double Weight { get; init; } = 1;

    /// <summary>The only rarity that it has, such as for a named sword of which there is no plain one, or null.</summary>
    public DefinitionId? Rarity { get; init; }

    /// <summary>Whether loot tables find it only once in a game, whatever its rarity, or null for what <see cref="ItemRarity.FoundOnce"/> says.</summary>
    public bool? FoundOnce { get; init; }
}
