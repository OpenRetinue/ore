// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Loot;

/// <summary>A part of a <see cref="LootTable{TItem}"/> from which one entry is drawn, or one for each of several times.</summary>
/// <typeparam name="TItem">The game's definitions of items.</typeparam>
/// <param name="Entries">What it can give.</param>
/// <param name="Chance">The probability that anything is drawn from it, from 0 to 1, or null for always.</param>
/// <param name="Times">How many times an entry is drawn, each time from all of them, or null for once.</param>
/// <param name="When">When it counts, or null for always. While it does not hold nothing is drawn from the pool.</param>
public sealed record LootPool<TItem>(IReadOnlyList<LootEntry<TItem>> Entries, Formula? Chance = null, LootAmount? Times = null, Condition? When = null)
    where TItem : class, IDefinition;
