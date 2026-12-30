// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Loot;

/// <summary>What can be in a chest or on a fallen enemy. Each pool is drawn from by itself, so one pool with one entry is something that
/// comes always or with a chance, and one with several entries is a choice.</summary>
/// <remarks>The formulas of a table read the variables that the game has, such as the luck of whoever opens the chest.</remarks>
/// <typeparam name="TItem">The game's definitions of items.</typeparam>
/// <param name="Id">The name by which others refer to it.</param>
/// <param name="Pools">Its parts, drawn in this order.</param>
public sealed record LootTable<TItem>(DefinitionId Id, IReadOnlyList<LootPool<TItem>> Pools) : IDefinition
    where TItem : class, IDefinition
{
    // Far more than anybody writes, and few enough for the stack.
    private const int MostDepth = 64;

    /// <summary>Its formulas, each with its place from the table on.</summary>
    internal IEnumerable<(string Path, Formula Formula)> Formulas =>
        Pools.SelectMany(static (pool, index) => FormulasOf(pool).Where(static one => one.Formula is not null)
            .Select(one => ($"$.pools[{index}]{(one.Entry is { } entry ? $".entries[{entry}]" : "")}.{one.Member}", one.Formula!)));

    /// <summary>Its conditions, each with its place from the table on.</summary>
    internal IEnumerable<(string Path, Condition Condition)> Conditions =>
        Pools.SelectMany(static (pool, index) => pool.Entries.Select(static (entry, at) => (Entry: (int?)at, entry.When)).Prepend((Entry: null, pool.When))
            .Where(static one => one.When is not null).Select(one => ($"$.pools[{index}]{(one.Entry is { } entry ? $".entries[{entry}]" : "")}.when", one.When!)));

    /// <summary>Draws from it. The same item can come several times.</summary>
    /// <param name="scope">The values of the variables.</param>
    /// <param name="random">The random numbers of the world, such as <see cref="Rules.RuleContext.Random"/>.</param>
    /// <param name="drops">Gets what was drawn, after what it has.</param>
    /// <exception cref="InvalidOperationException">A formula gives no usable number, a reference has no definition, or the tables lead in a
    /// circle, which <see cref="FindCircle"/> finds when loading.</exception>
    public void Draw(IFormulaScope scope, RandomNumbers random, List<LootDrop<TItem>> drops)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(drops);
        Draw(scope, random, drops, null, 0);
    }

    /// <inheritdoc cref="Draw(IFormulaScope, RandomNumbers, List{LootDrop{TItem}})"/>
    /// <param name="scope"></param>
    /// <param name="random"></param>
    /// <param name="drops"></param>
    /// <param name="limit">What may not be drawn again. Only entries with <see cref="LootEntry{TItem}.Fits"/> ask it, as the rarity of a named item is not known here.</param>
    internal void Draw(IFormulaScope scope, RandomNumbers random, List<LootDrop<TItem>> drops, LootLimit<TItem> limit) => Draw(scope, random, drops, limit, 0);

    /// <summary>Finds a way on which this table leads back to one that is already on it, or returns an empty list. Such tables could be
    /// drawn from without end, so ask this of every table when the content is loaded.</summary>
    /// <returns>The tables on the way, of which the last is among the others too.</returns>
    public IReadOnlyList<DefinitionId> FindCircle()
    {
        List<LootTable<TItem>> way = [];
        return LeadsInACircle(way, []) ? [.. way.Select(table => table.Id)] : [];
    }

    // Without the path, since most have no formula there.
    private static IEnumerable<(int? Entry, string Member, Formula? Formula)> FormulasOf(LootPool<TItem> pool) =>
    [
        (null, "chance", pool.Chance),
        (null, "times.least", pool.Times?.Least),
        (null, "times.most", pool.Times?.Most),
        .. pool.Entries.SelectMany(static (entry, index) => new (int?, string, Formula?)[]
        {
            (index, "weight", entry.Weight),
            (index, "amount.least", entry.Amount?.Least),
            (index, "amount.most", entry.Amount?.Most),
            (index, "level", entry.Level),
            (index, "levels.least", entry.Levels?.Least),
            (index, "levels.most", entry.Levels?.Most),
            (index, "piles.least", entry.Piles?.Least),
            (index, "piles.most", entry.Piles?.Most),
        }),
    ];

    private void Draw(IFormulaScope scope, RandomNumbers random, List<LootDrop<TItem>> drops, LootLimit<TItem>? limit, int depth)
    {
        if (depth > MostDepth)
        {
            throw new InvalidOperationException($"The loot table '{Id}' is more than {MostDepth} tables deep, so they probably lead in a circle.");
        }
        foreach (LootPool<TItem> pool in Pools)
        {
            if (pool.When?.Holds(scope) == false)
            {
                continue;
            }
            if (pool.Chance is { } chance && !random.Chance(Evaluate(chance, scope)))
            {
                continue;
            }
            for (int times = pool.Times?.Draw(scope, random) ?? 1; times > 0; times--)
            {
                LootEntry<TItem>? entry = Choose(pool.Entries, scope, random);
                if (entry?.Table is { } table)
                {
                    table.Definition.Draw(scope, random, drops, limit, depth + 1);
                }
                else if (entry?.Item is { } item && (entry.Amount?.Draw(scope, random) ?? 1) is > 0 and int amount)
                {
                    drops.Add(new(item.Definition, amount)
                    {
                        Level = GetLevel(entry, scope),
                        Rarity = entry.Rarity,
                        Modifiers = entry.Modifiers,
                        Piles = entry.Piles?.Draw(scope, random),
                        IsEndless = entry.Endless,
                    });
                }
                else if (entry?.Fits is not null && (entry.Amount?.Draw(scope, random) ?? 1) is > 0 and int count)
                {
                    LootChoice<TItem> choice = entry.Choice
                        ?? throw new InvalidOperationException($"The loot table '{Id}' says what an item has to be, which only a table of the entities of a game can do.");
                    if (choice.Draw(entry, count, GetLevel(entry, scope), scope, random, limit) is { } drop)
                    {
                        drops.Add(drop with { Piles = entry.Piles?.Draw(scope, random), IsEndless = entry.Endless, Modifiers = entry.Modifiers });
                    }
                }
            }
        }
    }

    private LootEntry<TItem>? Choose(IReadOnlyList<LootEntry<TItem>> entries, IFormulaScope scope, RandomNumbers random)
    {
        double all = 0;
        foreach (LootEntry<TItem> entry in entries)
        {
            all += GetWeight(entry, scope);
        }
        double left = random.NextDouble() * all;
        LootEntry<TItem>? last = null;
        foreach (LootEntry<TItem> entry in entries)
        {
            double weight = GetWeight(entry, scope);
            if (weight <= 0)
            {
                continue;
            }
            last = entry;
            left -= weight;
            if (left < 0)
            {
                break;
            }
        }
        // Rounding can leave a little after the last one.
        return last;
    }

    private int? GetLevel(LootEntry<TItem> entry, IFormulaScope scope) => entry.Level is { } level ? (int)Math.Clamp(Evaluate(level, scope), 0, int.MaxValue) : null;

    private double GetWeight(LootEntry<TItem> entry, IFormulaScope scope) =>
        entry.When?.Holds(scope) == false ? 0
        : entry.Weight is { } weight ? Math.Max(Evaluate(weight, scope), 0) : 1;

    private double Evaluate(Formula formula, IFormulaScope scope)
    {
        float value = formula.Evaluate(scope);
        return float.IsFinite(value) ? value
            : throw new InvalidOperationException($"'{formula}' in the loot table '{Id}' is {value}, which is no chance and no weight.");
    }

    private bool LeadsInACircle(List<LootTable<TItem>> way, HashSet<DefinitionId> cleared)
    {
        bool isOnWay = way.Exists(table => table.Id == Id);
        way.Add(this);
        if (isOnWay)
        {
            return true;
        }
        foreach (LootEntry<TItem> entry in Pools.SelectMany(pool => pool.Entries))
        {
            if (entry.Table is { } table && !cleared.Contains(table.Id) && table.TryGet(out LootTable<TItem>? next)
                && next.LeadsInACircle(way, cleared))
            {
                return true;
            }
        }
        way.RemoveAt(way.Count - 1);
        cleared.Add(Id);
        return false;
    }
}
