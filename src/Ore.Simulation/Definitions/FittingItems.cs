// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Loot;

namespace Ore.Simulation.Definitions;

/// <summary>The items that have the marks for one entry, and the choice among them by level, rarity and weight.</summary>
internal sealed class FittingItems(IReadOnlyList<EntityDefinition> items, ItemModifiers? modifiers) : LootChoice<EntityDefinition>
{
    private readonly EntityDefinition[] _items = [.. items];
    private readonly ItemModifiers? _modifiers = modifiers;

    /// <summary>All that have the marks.</summary>
    public IReadOnlyList<EntityDefinition> Items => _items;

    /// <summary>What an entry can give that asks for no level.</summary>
    public IEnumerable<EntityDefinition> WithoutLevel => _items.Where(static item => item.OnlyRarity is null);

    // What an entry asks for in one draw. The plain item is the one that was found among those that name no rarity.
    private readonly record struct Wanted(LevelRange Levels, int? Level, bool IsGiven, NearestLevels Nearest, LootLimit<EntityDefinition>? Limit)
    {
        public EntityDefinition? Plain { get; init; }

        // The level is as it is if the entry gives it, and otherwise moved into the levels of the item.
        public int? LevelOf(EntityDefinition? item) => IsGiven || item is null || Level is not { } level ? Level : Math.Clamp(level, item.Loot!.Levels.Least, item.Loot.Levels.Most);
    }

    public override LootDrop<EntityDefinition>? Draw(LootEntry<EntityDefinition> entry, int amount, int? level, IFormulaScope scope, RandomNumbers random, LootLimit<EntityDefinition>? limit)
    {
        LevelRange levels = entry.Levels?.GetRange(scope) is (int least, int most) ? new(least, most) : LevelRange.Any;
        Wanted wanted = new(levels, level ?? (entry.Levels is null ? null : levels.Draw(random)), level is not null, entry.OrNearest ?? NearestLevels.Below, limit);
        // It comes first, so that the shares of the rarities follow the levels of the items and not those of the entry.
        wanted = wanted with { Plain = Find([null], wanted, random)?.Item };
        return Find(GetRarities(entry, wanted, scope, random), wanted, random) is var (item, rarity) ? Make(item, amount, rarity, wanted) : null;
    }

    // The rarities to try one after the other, with null for an item without one.
    private IReadOnlyList<ItemRarity?> GetRarities(LootEntry<EntityDefinition> entry, in Wanted wanted, IFormulaScope scope, RandomNumbers random)
    {
        if (_modifiers is null || wanted.LevelOf(wanted.Plain) is not { } level)
        {
            return [null];
        }
        double luck = _modifiers.GetLuck(scope);
        if (_modifiers.DrawRarity(entry.Rarity, level, luck, random) is not { } drawn)
        {
            return [null];
        }
        IReadOnlyList<ItemRarity?> allowed = RarityChoice.InOrder(_modifiers.Rarities, drawn, level, random, luck, withOnlyNamed: true);
        if (allowed.Count == 0)
        {
            allowed = [null];
        }
        // The level is that of the plain item, so it says nothing about the items that name the rarity.
        return wanted.IsGiven || level >= drawn.LeastItemLevel ? allowed : [drawn, .. allowed];
    }

    // All rarities at the levels that were asked for go before any at others, or a high level would give only the lowest rarity.
    private (EntityDefinition Item, ItemRarity? Rarity)? Find(IReadOnlyList<ItemRarity?> rarities, in Wanted wanted, RandomNumbers random)
    {
        foreach (bool isNear in (ReadOnlySpan<bool>)(wanted.Nearest == NearestLevels.None ? [false] : [false, true]))
        {
            foreach (ItemRarity? rarity in rarities)
            {
                if ((isNear ? FindNearest(rarity, wanted) : 0) is { } distance && Choose(rarity, wanted, distance, random) is { } found)
                {
                    return (found, rarity);
                }
            }
        }
        return null;
    }

    private long? FindNearest(ItemRarity? rarity, in Wanted wanted)
    {
        long nearest = long.MaxValue;
        foreach (EntityDefinition item in _items)
        {
            if (Fits(item, rarity, wanted))
            {
                nearest = Math.Min(nearest, GetDistance(item.Loot!.Levels, wanted));
            }
        }
        return nearest == long.MaxValue ? null : nearest;
    }

    /// <summary>Whether an entry can ever give an item, at some level.</summary>
    public bool CanGive(LootEntry<EntityDefinition> entry)
    {
        bool hasPlain = _items.Any(static item => item.OnlyRarity is null);
        if (_modifiers is null || (entry.Level is null && entry.Levels is null))
        {
            return hasPlain;
        }
        IReadOnlyList<ItemRarity> rarities = _modifiers.Rarities;
        bool isListed = entry.Rarity is { Count: > 0 };
        ItemRarity[] first = [.. rarities.Where(one => isListed ? entry.Rarity!.TryGetValue(one.Id.Value, out double weight) && weight > 0 : RarityChoice.CanBeDrawn(one))];
        IReadOnlyList<ItemRarity> reached = RarityChoice.FindReached(rarities, first);
        if (reached.Any(rarity => _items.Any(item => item.OnlyRarity == rarity.Id)))
        {
            return true;
        }
        // A level can be too low for every rarity, and then an item comes without one.
        return hasPlain && (reached.Any(static one => !one.OnlyNamed) || first.Length == 0
            || (isListed ? Array.Exists(first, one => IsAbove(RarityChoice.FindReached(rarities, [one]))) : IsAbove(first)));

        static bool IsAbove(IReadOnlyList<ItemRarity> some) => some.All(static one => one.LeastItemLevel > 0);
    }

    private LootDrop<EntityDefinition> Make(EntityDefinition item, int amount, ItemRarity? rarity, in Wanted wanted)
    {
        LootDrop<EntityDefinition> drop = new(item, amount);
        if (_modifiers is not null && wanted.LevelOf(item) is { } level)
        {
            drop = drop with { Level = level, DrawnRarity = rarity?.Id ?? default(DefinitionId) };
        }
        if (wanted.Limit?.IsOnce(item, rarity) != true)
        {
            return drop;
        }
        wanted.Limit.Note(item, rarity);
        return drop with { Amount = 1, IsNoted = true };
    }

    // Items that name the rarity go before those that name none.
    private EntityDefinition? Choose(ItemRarity? rarity, in Wanted wanted, long distance, RandomNumbers random) =>
        (rarity is null ? null : Choose(rarity, isNamed: true, wanted, distance, random)) ?? Choose(rarity, isNamed: false, wanted, distance, random);

    private EntityDefinition? Choose(ItemRarity? rarity, bool isNamed, in Wanted wanted, long distance, RandomNumbers random)
    {
        double all = 0;
        foreach (EntityDefinition item in _items)
        {
            all += Counts(item, wanted) ? item.Loot!.Weight : 0;
        }
        if (all <= 0)
        {
            return null;
        }
        double left = random.NextDouble() * all;
        EntityDefinition? last = null;
        foreach (EntityDefinition item in _items)
        {
            if (!Counts(item, wanted))
            {
                continue;
            }
            last = item;
            left -= item.Loot!.Weight;
            if (left < 0)
            {
                break;
            }
        }
        return last;

        bool Counts(EntityDefinition item, in Wanted wanted) =>
            item.OnlyRarity is not null == isNamed && Fits(item, rarity, wanted) && GetDistance(item.Loot!.Levels, wanted) == distance;
    }

    // Whether an item can come in a rarity. Of those that name none it is only the plain item, or others in its place if it is gone in the rarity.
    private static bool Fits(EntityDefinition item, ItemRarity? rarity, in Wanted wanted) =>
        wanted.Limit?.IsGone(item, rarity) != true
        && (item.OnlyRarity is { } own ? own == rarity?.Id
            : wanted.Plain is not { } plain ? rarity is null
            : Allows(rarity, item, wanted) && (item == plain || (wanted.Limit?.IsGone(plain, rarity) == true && Allows(rarity, plain, wanted))));

    private static bool Allows(ItemRarity? rarity, EntityDefinition item, in Wanted wanted) =>
        rarity is null || (!rarity.OnlyNamed && wanted.LevelOf(item) >= rarity.LeastItemLevel);

    // How far the levels of an item are from those that the entry asks for, 0 for one in common.
    private static long GetDistance(LevelRange has, in Wanted wanted) =>
        has.Most < wanted.Levels.Least ? (wanted.Nearest == NearestLevels.None ? long.MaxValue : (long)wanted.Levels.Least - has.Most)
        : has.Least <= wanted.Levels.Most ? 0
        : wanted.Nearest == NearestLevels.Any ? (long)has.Least - wanted.Levels.Most
        : long.MaxValue;
}
