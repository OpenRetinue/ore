// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Frozen;
using Ore.Simulation.Items.Modifiers;

namespace Ore.Simulation.Definitions;

/// <summary>How <see cref="LootOdds.Draw"/> draws.</summary>
public sealed record LootOddsOptions
{
    /// <summary>How many times it draws from the table.</summary>
    public int Rolls { get; init; } = 100_000;

    /// <summary>What the random numbers start from. The same seed gives the same result.</summary>
    public ulong Seed { get; init; } = 1;

    /// <summary>What the formulas and conditions of the table and the luck of <see cref="ModifierOptions"/> read, each name as they write it, such as <c>level</c>, <c>killer.luck</c>,
    /// <c>base(level)</c> or <c>killer.holds(rusty_key)</c>. A flag is 1 or 0, and a choice the place of its name, from 0.</summary>
    public IReadOnlyDictionary<string, float> Values { get; init; } = FrozenDictionary<string, float>.Empty;

    /// <summary>Whether an item of <see cref="ItemRarity.FoundOnce"/> or <see cref="ItemLoot.FoundOnce"/> comes only once in all rolls, as in a whole game. Otherwise each roll
    /// can give it, as for the first enemy who dies.</summary>
    public bool KeepsFound { get; init; }
}
