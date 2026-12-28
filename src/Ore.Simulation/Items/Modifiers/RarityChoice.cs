// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Items.Modifiers;

/// <summary>Chooses the rarity of an item for its level.</summary>
public static class RarityChoice
{
    /// <summary>One of the rarities that <paramref name="itemLevel"/> allows, by their weights, or null when none does.</summary>
    /// <param name="rarities">All rarities.</param>
    /// <param name="itemLevel">The item level.</param>
    /// <param name="random">The random numbers of the world.</param>
    /// <param name="luck">What <see cref="ItemRarity.WeightPerLuck"/> counts for.</param>
    /// <param name="withOnlyNamed">Whether those that are <see cref="ItemRarity.OnlyNamed"/> count too.</param>
    public static ItemRarity? Draw(IReadOnlyList<ItemRarity> rarities, int itemLevel, RandomNumbers random, double luck = 0, bool withOnlyNamed = false)
    {
        ArgumentNullException.ThrowIfNull(rarities);
        ArgumentNullException.ThrowIfNull(random);
        double all = 0;
        foreach (ItemRarity rarity in rarities)
        {
            all += WeightAt(rarity, itemLevel, luck, withOnlyNamed);
        }
        double left = random.NextDouble() * all;
        ItemRarity? last = null;
        foreach (ItemRarity rarity in rarities)
        {
            double weight = WeightAt(rarity, itemLevel, luck, withOnlyNamed);
            if (weight <= 0)
            {
                continue;
            }
            last = rarity;
            left -= weight;
            if (left < 0)
            {
                break;
            }
        }
        return last;
    }

    /// <summary><paramref name="wanted"/> when <paramref name="itemLevel"/> allows it, else the highest lower rank that the level
    /// allows and that is not <see cref="ItemRarity.OnlyNamed"/>, or null.</summary>
    public static ItemRarity? ForLevel(IReadOnlyList<ItemRarity> rarities, ItemRarity wanted, int itemLevel)
    {
        ArgumentNullException.ThrowIfNull(rarities);
        ArgumentNullException.ThrowIfNull(wanted);
        if (itemLevel >= wanted.LeastItemLevel)
        {
            return wanted;
        }
        ItemRarity? best = null;
        foreach (ItemRarity rarity in rarities)
        {
            if (rarity.Rank < wanted.Rank && !rarity.OnlyNamed && itemLevel >= rarity.LeastItemLevel && (best is null || rarity.Rank > best.Rank))
            {
                best = rarity;
            }
        }
        return best;
    }

    /// <summary>The rarity to try when nothing of <paramref name="rarity"/> fits: its <see cref="ItemRarity.Else"/> or the next lower rank, or null.</summary>
    public static ItemRarity? Next(IReadOnlyList<ItemRarity> rarities, ItemRarity rarity)
    {
        ArgumentNullException.ThrowIfNull(rarities);
        ArgumentNullException.ThrowIfNull(rarity);
        ItemRarity? best = null;
        foreach (ItemRarity other in rarities)
        {
            if (rarity.Else is { } wanted ? other.Id == wanted : other.Rank < rarity.Rank && (best is null || other.Rank > best.Rank))
            {
                best = other;
            }
        }
        return best;
    }

    /// <summary>The rarity of the next higher rank that is not <see cref="ItemRarity.OnlyNamed"/>, whatever level it needs, or null. Without a rank it is the lowest.</summary>
    internal static ItemRarity? Above(IReadOnlyList<ItemRarity> rarities, int? rank)
    {
        ItemRarity? best = null;
        foreach (ItemRarity rarity in rarities)
        {
            if (!rarity.OnlyNamed && !(rarity.Rank <= rank) && (best is null || rarity.Rank < best.Rank))
            {
                best = rarity;
            }
        }
        return best;
    }

    private static double WeightAt(ItemRarity rarity, int itemLevel, double luck, bool withOnlyNamed) =>
        itemLevel >= rarity.LeastItemLevel && (withOnlyNamed || !rarity.OnlyNamed) ? Math.Max(rarity.Weight + (luck * rarity.WeightPerLuck), 0) : 0;
}
