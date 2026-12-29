// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Loot;

namespace Ore.Simulation.Definitions;

/// <summary>What a loot table gave in many rolls, for a test or a tool that looks at the content of a game.</summary>
public sealed class LootOdds
{
    private readonly EntityDefinitions _entities;

    private LootOdds(EntityDefinitions entities, DefinitionId table, LootOddsOptions options) => (_entities, Table, Options) = (entities, table, options);

    /// <summary>The table.</summary>
    public DefinitionId Table { get; }

    /// <summary>How it was drawn from.</summary>
    public LootOddsOptions Options { get; }

    /// <summary>The rolls that gave nothing.</summary>
    public LootShare Nothing { get; private init; }

    /// <summary>The definitions that came, the most frequent first.</summary>
    public IReadOnlyDictionary<DefinitionId, LootFound> Items { get; private init; } = null!;

    /// <summary>The marks of the definitions that came, the most frequent first.</summary>
    public IReadOnlyDictionary<DefinitionId, LootFound> Marks { get; private init; } = null!;

    /// <summary>The rarities, by rank, as shares of the items with an item level. The default id stands for those without a rarity.</summary>
    public IReadOnlyDictionary<DefinitionId, LootShare> Rarities { get; private init; } = null!;

    /// <summary>The numbers of modifiers, as shares of the items with an item level.</summary>
    public IReadOnlyDictionary<int, LootShare> ModifierCounts { get; private init; } = null!;

    /// <summary>The item levels, or null if no item had one.</summary>
    public LootLevels? Levels { get; private init; }

    /// <summary>The definitions that never came, of those that the table and the tables in it name or that have the marks for one of their entries.</summary>
    public IReadOnlyList<DefinitionId> Never { get; private init; } = null!;

    /// <summary>Draws from a table many times, as when an entity drops it. It needs no world, only that the game is built.</summary>
    /// <param name="entities">The definitions of the game.</param>
    /// <param name="table">The table.</param>
    /// <param name="options">How to draw.</param>
    /// <exception cref="ArgumentException">There is no such table, it leads in a circle, or it reads something that has no value in <see cref="LootOddsOptions.Values"/>.</exception>
    /// <exception cref="InvalidOperationException">A formula gives no usable number.</exception>
    public static LootOdds Draw(EntityDefinitions entities, DefinitionId table, LootOddsOptions options)
    {
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Rolls, nameof(options));
        LootTable<EntityDefinition> first = entities.FindTable(table) ?? throw new ArgumentException($"There is no loot table '{table}'.", nameof(table));
        if (first.FindCircle() is { Count: > 0 } circle)
        {
            throw new ArgumentException($"The loot tables lead in a circle: {string.Join(", ", circle)}.", nameof(table));
        }
        List<LootTable<EntityDefinition>> tables = EntityDefinitions.TablesIn(first);
        LootEntry<EntityDefinition>[] entries = [.. tables.SelectMany(static one => one.Pools).SelectMany(static pool => pool.Entries)];
        EntityDefinition[] possible = [.. entries.SelectMany(static entry => entry.Item is { } item ? [item.Definition] : (entry.Choice as FittingItems)?.Items ?? []).Distinct()];
        bool hasLevels = Array.Exists(entries, static entry => entry.Level is not null || entry.Levels is not null) || Array.Exists(possible, static item => item.Made is not null);
        LootValues values = FindValues(entities, tables, options, hasLevels ? entities.Modifiers?.Luck : null);

        DrawnItems drawn = new(entities);
        RandomNumbers random = new(options.Seed);
        FoundOnce.Limit limit = new([], []);
        List<DrawnItem> items = [];
        (AmountTally found, AmountTally marks) = (new(), new());
        (ShareTally<DefinitionId> rarities, ShareTally<int> counts) = (new(), new());
        int nothing = 0;
        (long made, long levels, int least, int most) = (0, 0, int.MaxValue, int.MinValue);
        for (int roll = 0; roll < options.Rolls; roll++)
        {
            if (!options.KeepsFound)
            {
                limit = new([], []);
            }
            items.Clear();
            drawn.Draw(first, values, random, limit, items);
            nothing += items.Count == 0 ? 1 : 0;
            foreach (DrawnItem item in items)
            {
                found.Add(item.What.Id, item.Amount);
                foreach (DefinitionId mark in item.What.Marks.Distinct())
                {
                    marks.Add(mark, item.Amount);
                }
                if (item.Made is { } how)
                {
                    rarities.Add(how.Rarity ?? default);
                    counts.Add(how.Modifiers.Count);
                    (made, levels, least, most) = (made + 1, levels + how.Level, Math.Min(least, how.Level), Math.Max(most, how.Level));
                }
            }
            found.EndRoll();
            marks.EndRoll();
            rarities.EndRoll();
            counts.EndRoll();
        }

        OrderedDictionary<DefinitionId, LootFound> came = found.Find(options.Rolls);
        return new(entities, first.Id, options)
        {
            Nothing = AmountTally.ShareOf(nothing, options.Rolls),
            Items = came,
            Marks = marks.Find(options.Rolls),
            Rarities = rarities.Find(Comparer<DefinitionId>.Create((one, other) => RankOf(one).CompareTo(RankOf(other)))),
            ModifierCounts = counts.Find(Comparer<int>.Default),
            Levels = made == 0 ? null : new(least, levels / (double)made, most),
            Never = [.. possible.Select(static item => item.Id).Where(id => !came.ContainsKey(id)).OrderBy(static id => id.Value, StringComparer.OrdinalIgnoreCase)],
        };

        (int Rank, string Id) RankOf(DefinitionId rarity) => (entities.Modifiers?.FindRarity(rarity)?.Rank ?? int.MinValue, rarity.Value);
    }

    /// <summary>How often a definition came, also if it never did.</summary>
    /// <exception cref="ArgumentException">The game has no such definition.</exception>
    public LootFound OfItem(DefinitionId id) =>
        Items.TryGetValue(id, out LootFound found) ? found
        : _entities.Find(id) is not null ? NeverFound : throw new ArgumentException($"There is no entity definition '{id}'.", nameof(id));

    /// <summary>How often anything with a mark came, also if it never did.</summary>
    /// <exception cref="ArgumentException">Nothing in the game has the mark.</exception>
    public LootFound OfMark(DefinitionId mark) =>
        Marks.TryGetValue(mark, out LootFound found) ? found
        : _entities.All.Any(one => one.Marks.Contains(mark)) ? NeverFound : throw new ArgumentException($"Nothing has the mark '{mark}'.", nameof(mark));

    private LootFound NeverFound => new(AmountTally.ShareOf(0, Options.Rolls), 0, 0, 0);

    /// <summary>All of it as text in columns, for a console.</summary>
    public string ToText()
    {
        List<string[]> rows = [["", "rolls", "share", "+/-", "mean", "least", "most"], ["nothing", .. Write(Nothing)]];
        AddFound("item", Items);
        AddFound("mark", Marks);
        AddShares("rarity", Rarities.Select(static one => (one.Key == default ? "(none)" : one.Key.Value, one.Value)));
        AddShares("modifiers", ModifierCounts.Select(static one => (one.Key.ToString(CultureInfo.InvariantCulture), one.Value)));
        if (Levels is { } levels)
        {
            rows.AddRange([[], ["", "", "", "", "mean", "least", "most"], ["item level", "", "", "", Write(levels.Mean), Write(levels.Least), Write(levels.Most)]]);
        }

        int[] widths = [.. Enumerable.Range(0, rows[0].Length).Select(column => rows.Max(row => column < row.Length ? row[column].Length : 0))];
        StringBuilder text = new(string.Create(CultureInfo.InvariantCulture, $"{Table}: {Options.Rolls:N0} rolls, seed {Options.Seed}, items that are found once {(Options.KeepsFound ? "come once in all rolls" : "can come in each roll")}\n\n"));
        foreach (string[] row in rows)
        {
            text.Append(string.Join("  ", row.Select((cell, column) => column == 0 ? cell.PadRight(widths[0]) : cell.PadLeft(widths[column]))).TrimEnd()).Append('\n');
        }
        return Never.Count == 0 ? text.ToString() : text.Append(CultureInfo.InvariantCulture, $"\nnever came: {string.Join(", ", Never)}\n").ToString();

        void AddFound(string kind, IReadOnlyDictionary<DefinitionId, LootFound> all)
        {
            if (all.Count > 0)
            {
                rows.AddRange([[], [kind, .. rows[0][1..]], .. all.Select(static one => (string[])[one.Key.Value, .. Write(one.Value.Rolls), Write(one.Value.Mean), Write(one.Value.Least), Write(one.Value.Most)])]);
            }
        }

        void AddShares(string kind, IEnumerable<(string Name, LootShare Share)> all)
        {
            string[][] lines = [.. all.Select(static one => (string[])[one.Name, .. Write(one.Share)])];
            if (lines.Length > 0)
            {
                rows.AddRange([[], [kind, "items", "share", "+/-"], .. lines]);
            }
        }
    }

    private static string[] Write(LootShare share) => [Write(share.Count), WritePercent(share.Share), WritePercent(share.StandardError)];

    private static string Write(long number) => number.ToString("N0", CultureInfo.InvariantCulture);

    private static string Write(double number) => number.ToString("N2", CultureInfo.InvariantCulture);

    private static string WritePercent(double share) => share.ToString("0.000%", CultureInfo.InvariantCulture);

    private static LootValues FindValues(EntityDefinitions entities, List<LootTable<EntityDefinition>> tables, LootOddsOptions options, Formula? luck)
    {
        LootValues values = new(entities.Names, options.Values);
        foreach (LootTable<EntityDefinition> table in tables)
        {
            foreach ((_, Formula formula) in table.Formulas)
            {
                formula.ReadAll(values);
            }
            foreach ((_, Condition condition) in table.Conditions)
            {
                condition.ReadAll(values);
            }
        }
        luck?.ReadAll(values);
        return values.Missing.Count == 0 ? values
            : throw new ArgumentException($"The loot table '{tables[0].Id}' reads what has no value: {string.Join(", ", values.Missing.Select(static name => $"'{name}'"))}. Add each to '{nameof(LootOddsOptions.Values)}'.", nameof(options));
    }
}
