// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>A rarity of items, such as common or rare: how likely it is, from which item level, and how many modifiers it gives.</summary>
/// <param name="Id">Its name in content.</param>
/// <param name="Rank">Its place among the rarities. A rarity that an item cannot have gives way to the next lower rank, or to its <see cref="Else"/>.</param>
public sealed record ItemRarity(DefinitionId Id, int Rank) : IDefinition
{
    /// <summary>How likely it is against the other rarities that the level allows.</summary>
    public double Weight { get; init; } = 1;

    /// <summary>What each point of luck adds to <see cref="Weight"/>.</summary>
    public double WeightPerLuck { get; init; }

    /// <summary>Whether only an item that names it can have it, as <see cref="Definitions.ItemLoot.Rarity"/>, or one whose loot entry lists it.</summary>
    public bool OnlyNamed { get; init; }

    /// <summary>Whether loot tables find each item only once in a game in this rarity, such as for unique ones. It counts as found once it is drawn, whether anybody takes it or not.
    /// After that the draw goes on as if the item did not fit.</summary>
    public bool FoundOnce { get; init; }

    /// <summary>What takes its place when the item level is too low for it or no item can have it, or null for the next lower rank.</summary>
    public RarityElse? Else { get; init; }

    /// <summary>The lowest item level that may have it.</summary>
    public int LeastItemLevel { get; init; }

    /// <summary>The numbers of modifiers it may give. None gives none.</summary>
    public IReadOnlyList<ModifierCount> Counts { get; init; } = [];

    /// <summary>How much each unit of a finder's luck multiplies the weights of the counts above 0, such as 0.01 for one percent.</summary>
    public double LuckScale { get; init; }

    /// <summary>How many of its modifiers can be a <see cref="ModifierSlot.Prefix"/>, whatever <see cref="Counts"/> draws.</summary>
    public int MostPrefixes { get; init; } = 1;

    /// <summary>How many of its modifiers can be a <see cref="ModifierSlot.Suffix"/>, whatever <see cref="Counts"/> draws.</summary>
    public int MostSuffixes { get; init; } = 1;

    /// <summary>The slot that its modifiers go into as long as one fits there and it has room. Only then do they go into the other. Null for no order.</summary>
    public ModifierSlot? FillsFirst { get; init; }

    /// <summary>The number of modifiers for an item of <paramref name="itemLevel"/>. An item of level 0 has none.</summary>
    public int DrawCount(int itemLevel, double luck, RandomNumbers random) => DrawCount(itemLevel, luck, random, above: -1);

    /// <summary>Draws only among the counts above a number, or gives 0 if there is none.</summary>
    internal int DrawCount(int itemLevel, double luck, RandomNumbers random, int above)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (itemLevel <= 0 || Counts.Count == 0)
        {
            return 0;
        }
        double scale = Math.Max(1 + (luck * LuckScale), 0);
        double all = 0;
        foreach (ModifierCount count in Counts)
        {
            all += WeightOf(count, scale, above);
        }
        double left = random.NextDouble() * all;
        int chosen = 0;
        foreach (ModifierCount count in Counts)
        {
            double weight = WeightOf(count, scale, above);
            if (weight <= 0)
            {
                continue;
            }
            chosen = count.Count;
            left -= weight;
            if (left < 0)
            {
                break;
            }
        }
        return chosen;
    }

    private static double WeightOf(ModifierCount count, double scale, int above) =>
        count.Count <= above ? 0 : Math.Max(count.Weight, 0) * (count.Count > 0 ? scale : 1);
}
