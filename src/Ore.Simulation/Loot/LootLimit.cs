// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items.Modifiers;

namespace Ore.Simulation.Loot;

/// <summary>Knows what a draw may not give again. It lasts for one draw.</summary>
internal abstract class LootLimit<TItem>
    where TItem : class, IDefinition
{
    /// <summary>Whether an item is found only once in a rarity.</summary>
    public abstract bool IsOnce(TItem item, ItemRarity? rarity);

    /// <summary>Whether it has been found, and is not to be found again in this rarity.</summary>
    public abstract bool IsGone(TItem item, ItemRarity? rarity);

    /// <summary>Says that an item is drawn. From then on it is gone, if it is found only once.</summary>
    public abstract void Note(TItem item, ItemRarity? rarity);
}
