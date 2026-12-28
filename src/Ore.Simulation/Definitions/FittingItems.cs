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

    /// <summary>What an entry can give that asks for no level.</summary>
    public IEnumerable<EntityDefinition> WithoutLevel => _items.Where(static item => item.OnlyRarity is null);

    // What an entry asks for in one draw. The item level is given if the entry says it, and otherwise moved into the levels of the item.
    private readonly record struct Wanted(LevelRange Levels, int? Level, bool IsGiven, NearestLevels Nearest, LootLimit<EntityDefinition>? Limit);

    public override LootDrop<EntityDefinition>? Draw(LootEntry<EntityDefinition> entry, int amount, int? level, IFormulaScope scope, RandomNumbers random, LootLimit<EntityDefinition>? limit)
    {
        LevelRange levels = entry.Levels?.GetRange(scope) is (int least, int most) ? new(least, most) : LevelRange.Any;
        Wanted wanted = new(levels, level ?? (entry.Levels is null ? null : levels.Draw(random)), level is not null, entry.OrNearest ?? NearestLevels.Below, limit);
        ItemRarity? drawn = _modifiers is not null && wanted.Level is { } at ? _modifiers.DrawRarity(entry.Rarity, at, scope, random) : null;
        // All rarities at the levels that were asked for go before any at others, or a high level would give only the lowest rarity.
        return Draw(amount, drawn, wanted, isNear: false, random) ?? (wanted.Nearest == NearestLevels.None ? null : Draw(amount, drawn, wanted, isNear: true, random));
    }

    // Goes from the drawn rarity to the next ones until one has an item.
    private LootDrop<EntityDefinition>? Draw(int amount, ItemRarity? rarity, in Wanted wanted, bool isNear, RandomNumbers random)
    {
        while (true)
        {
            if ((isNear ? FindNearest(rarity, wanted) : 0) is { } distance && Choose(rarity, wanted, distance, random) is { } found)
            {
                LootDrop<EntityDefinition> drop = Make(found, amount, rarity, wanted);
                if (wanted.Limit?.IsOnce(found, rarity) != true)
                {
                    return drop;
                }
                wanted.Limit.Note(found, rarity);
                return drop with { Amount = 1, IsNoted = true };
            }
            if (rarity is null || RarityChoice.Next(_modifiers!.Rarities, rarity) is not { } next)
            {
                return null;
            }
            rarity = next;
        }
    }

    private long? FindNearest(ItemRarity? rarity, in Wanted wanted)
    {
        long nearest = long.MaxValue;
        foreach (EntityDefinition item in _items)
        {
            if (GetLevels(item, rarity, wanted) is { } has)
            {
                nearest = Math.Min(nearest, GetDistance(has, wanted));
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
        ItemRarity[] first = [.. entry.Rarity is { Count: > 0 } listed
            ? rarities.Where(one => listed.TryGetValue(one.Id.Value, out double weight) && weight > 0)
            : rarities.Where(static one => one.Weight > 0 || one.WeightPerLuck != 0)];
        // A level can be too low for every rarity, and then the draw goes on without one.
        if (hasPlain && (entry.Rarity is { Count: > 0 } ? Array.Exists(first, one => RarityChoice.ForLevel(rarities, one, 0) is null) : Array.TrueForAll(first, static one => one.LeastItemLevel > 0)))
        {
            return true;
        }
        Queue<ItemRarity> left = new(first);
        HashSet<DefinitionId> seen = [];
        while (left.TryDequeue(out ItemRarity? rarity))
        {
            if (!seen.Add(rarity.Id))
            {
                continue;
            }
            if (_items.Any(item => item.OnlyRarity == rarity.Id) || (hasPlain && !rarity.OnlyNamed))
            {
                return true;
            }
            if (RarityChoice.Next(rarities, rarity) is { } next)
            {
                left.Enqueue(next);
            }
            // The level can be too low for it.
            if (RarityChoice.ForLevel(rarities, rarity, rarity.LeastItemLevel - 1) is { } lower)
            {
                left.Enqueue(lower);
            }
        }
        return hasPlain && seen.Count == 0;
    }

    private LootDrop<EntityDefinition> Make(EntityDefinition item, int amount, ItemRarity? rarity, in Wanted wanted)
    {
        if (_modifiers is null || wanted.Level is not { } level)
        {
            return new(item, amount);
        }
        LevelRange has = GetLevels(item, rarity, wanted)!.Value;
        return new(item, amount) { Level = wanted.IsGiven ? level : Math.Clamp(level, has.Least, has.Most), DrawnRarity = rarity?.Id ?? default };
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
            item.OnlyRarity is not null == isNamed && GetLevels(item, rarity, wanted) is { } has && GetDistance(has, wanted) == distance;
    }

    // The levels at which an item is found in a rarity, or null for never. A rarity of its own does not narrow them.
    private static LevelRange? GetLevels(EntityDefinition item, ItemRarity? rarity, in Wanted wanted)
    {
        ItemLoot loot = item.Loot!;
        if (wanted.Limit?.IsGone(item, rarity) == true)
        {
            return null;
        }
        if (item.OnlyRarity is { } own)
        {
            return own == rarity?.Id ? loot.Levels : null;
        }
        if (rarity is null)
        {
            return loot.Levels;
        }
        if (rarity.OnlyNamed)
        {
            return null;
        }
        if (wanted.IsGiven)
        {
            return wanted.Level >= rarity.LeastItemLevel ? loot.Levels : null;
        }
        return loot.Levels.Most >= rarity.LeastItemLevel ? new(Math.Max(loot.Levels.Least, rarity.LeastItemLevel), loot.Levels.Most) : null;
    }

    // How far the levels of an item are from those that the entry asks for, 0 for one in common.
    private static long GetDistance(LevelRange has, in Wanted wanted) =>
        has.Most < wanted.Levels.Least ? (wanted.Nearest == NearestLevels.None ? long.MaxValue : (long)wanted.Levels.Least - has.Most)
        : has.Least <= wanted.Levels.Most ? 0
        : wanted.Nearest == NearestLevels.Any ? (long)has.Least - wanted.Levels.Most
        : long.MaxValue;
}
