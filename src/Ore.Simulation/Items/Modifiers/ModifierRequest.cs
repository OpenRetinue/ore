// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>What an item asks of its modifiers: its marks, its rarity and level, how many, and how many of each slot at most.</summary>
internal readonly record struct ModifierRequest(
    IReadOnlySet<DefinitionId> Marks, DefinitionId Rarity, int ItemLevel, int Count, int MostPrefixes, int MostSuffixes)
{
    /// <summary>What an item of a rarity asks, with as many of each slot at most as the rarity allows.</summary>
    public static ModifierRequest For(ItemRarity rarity, IReadOnlySet<DefinitionId> marks, int itemLevel, int count)
    {
        ArgumentNullException.ThrowIfNull(rarity);
        return new ModifierRequest(marks, rarity.Id, itemLevel, count, rarity.MostPrefixes, rarity.MostSuffixes);
    }
}
