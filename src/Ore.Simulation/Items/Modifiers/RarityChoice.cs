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

    /// <summary><paramref name="wanted"/> when <paramref name="itemLevel"/> allows it, else the first that takes its place, or null.</summary>
    /// <inheritdoc cref="InOrder"/>
    public static ItemRarity? ForLevel(IReadOnlyList<ItemRarity> rarities, ItemRarity wanted, int itemLevel, RandomNumbers random, double luck = 0) =>
        InOrder(rarities, wanted, itemLevel, random, luck) is [ItemRarity first, ..] ? first : null;

    /// <summary>The rarities to try one after the other: <paramref name="wanted"/>, and then what each gives way to by its <see cref="ItemRarity.Else"/> or the next lower rank.
    /// Those that the level does not allow are left out.</summary>
    /// <param name="rarities">All rarities.</param>
    /// <param name="wanted">The first one. It may be <see cref="ItemRarity.OnlyNamed"/>.</param>
    /// <param name="itemLevel">The item level.</param>
    /// <param name="random">The random numbers of the world.</param>
    /// <param name="luck">What <see cref="ItemRarity.WeightPerLuck"/> counts for where one is drawn.</param>
    /// <param name="withOnlyNamed">Whether others that are <see cref="ItemRarity.OnlyNamed"/> count too.</param>
    public static IReadOnlyList<ItemRarity> InOrder(IReadOnlyList<ItemRarity> rarities, ItemRarity wanted, int itemLevel, RandomNumbers random, double luck = 0, bool withOnlyNamed = false)
    {
        ArgumentNullException.ThrowIfNull(rarities);
        ArgumentNullException.ThrowIfNull(wanted);
        // Each draw gives one that was not tried, and the content is refused if the others lead in a circle, so this ends.
        List<ItemRarity> tried = [];
        ItemRarity? next = wanted;
        while (next is not null)
        {
            tried.Add(next);
            next = next.Else is { Drawn: true } ? Draw([.. rarities.Except(tried)], itemLevel, random, luck, withOnlyNamed) : FindElse(rarities, next);
        }
        return [.. tried.Distinct().Where(one => itemLevel >= one.LeastItemLevel && (withOnlyNamed || !one.OnlyNamed || one == wanted))];
    }

    /// <summary>The one rarity that takes the place of another: the one that it names, or the next lower rank. Null if there is none or if it is drawn.</summary>
    internal static ItemRarity? FindElse(IReadOnlyList<ItemRarity> rarities, ItemRarity rarity) =>
        rarity.Else is { } other ? rarities.FirstOrDefault(one => one.Id == other.Rarity)
            : rarities.Where(one => one.Rank < rarity.Rank).MaxBy(static one => one.Rank);

    /// <summary>All rarities to which some can lead, at any level, with themselves.</summary>
    internal static IReadOnlyList<ItemRarity> FindReached(IReadOnlyList<ItemRarity> rarities, IEnumerable<ItemRarity> first)
    {
        List<ItemRarity> reached = [.. first];
        for (int index = 0; index < reached.Count; index++)
        {
            IEnumerable<ItemRarity> next = reached[index].Else is { Drawn: true } ? rarities.Where(CanBeDrawn) : FindElse(rarities, reached[index]) is { } one ? [one] : [];
            reached.AddRange(next.Except(reached).ToArray());
        }
        return reached;
    }

    /// <summary>Whether a rarity can be drawn at some level and luck where an entry lists none.</summary>
    internal static bool CanBeDrawn(ItemRarity rarity) => rarity.Weight > 0 || rarity.WeightPerLuck != 0;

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
