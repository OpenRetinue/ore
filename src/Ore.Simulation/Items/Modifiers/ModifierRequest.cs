// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>What an item asks of its modifiers: its marks, its rarity and level, how many, how many of each slot at most, and which slot is filled first.</summary>
internal readonly record struct ModifierRequest(
    IReadOnlySet<DefinitionId> Marks, DefinitionId Rarity, int ItemLevel, int Count, int MostPrefixes, int MostSuffixes, ModifierSlot? FillsFirst = null)
{
    /// <summary>What an item of a rarity asks, with the room and the order of the slots that the rarity gives.</summary>
    public static ModifierRequest For(ItemRarity rarity, IReadOnlySet<DefinitionId> marks, int itemLevel, int count)
    {
        ArgumentNullException.ThrowIfNull(rarity);
        return new ModifierRequest(marks, rarity.Id, itemLevel, count, rarity.MostPrefixes, rarity.MostSuffixes, rarity.FillsFirst);
    }
}
