// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Loot;

/// <summary>Finds the items for an entry that says what an item has to be. It is made once the content is loaded.</summary>
internal abstract class LootChoice<TItem>
    where TItem : class, IDefinition
{
    /// <summary>Draws one item, or null if none fits.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="amount">How many of the item.</param>
    /// <param name="level">What <see cref="LootEntry{TItem}.Level"/> gives, or null.</param>
    /// <param name="scope">The values of the variables.</param>
    /// <param name="random">The random numbers of the world.</param>
    /// <param name="limit">What may not be drawn again, or null.</param>
    public abstract LootDrop<TItem>? Draw(LootEntry<TItem> entry, int amount, int? level, IFormulaScope scope, RandomNumbers random, LootLimit<TItem>? limit);
}
