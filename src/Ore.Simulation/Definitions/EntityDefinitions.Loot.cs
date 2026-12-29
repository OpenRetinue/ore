// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Loot;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Trade;

namespace Ore.Simulation.Definitions;

/// <content>What loot tables give, and what is wrong with them.</content>
public sealed partial class EntityDefinitions
{
    internal IFormulaScope GetLootScope(WorldView world, EntityId holder) =>
        _options.GetLootScope?.Invoke(world, holder) ?? new FactScope(Names, world, (FactNames.Owner, holder), (Drop.Killer, default)) { MayLack = Drop.Killer };

    /// <summary>Draws one entity, or null if the table gives nothing this time.</summary>
    internal EntityDefinition? DrawOne(LootTable<EntityDefinition> table, RuleContext rule)
    {
        List<LootDrop<EntityDefinition>> drops = [];
        table.Draw(GetLootScope(rule.World, rule.Owner), rule.Random, drops);
        return drops.Count > 0 ? drops[0].Item : null;
    }

    /// <summary>The loot table with an id, or null if there is none.</summary>
    internal Func<DefinitionId, LootTable<EntityDefinition>?> FindTable { get; set; } = static _ => null;

    /// <summary>What loot tables have found that they find only once.</summary>
    internal FoundOnce Found { get; set; } = null!;

    /// <summary>Why no store can have what a table gives, or null.</summary>
    internal string? FindFaultOfStock(LootTable<EntityDefinition> table) =>
        table.FindCircle() is { Count: > 0 } circle ? $"The loot tables lead in a circle: {string.Join(", ", circle)}."
        : ItemsIn(table).FirstOrDefault(static item => !item.IsItem) is { } other ? $"'{other.Id}' is no item, so no store has it."
        : FindReader(table, static role => role is not (FactNames.Owner or StoreRule.Visitor)) is { } reader
            ? $"The table '{reader.Table}' reads the '{reader.Role}', and there is only the store, without a role, and the '{StoreRule.Visitor}'."
        : null;

    // The first table, of one and of those that it draws from, with something of which only a store never runs out.
    private static string? FindEndlessIn(LootTable<EntityDefinition> table) =>
        TablesIn(table).FirstOrDefault(static one => one.Pools.Any(static pool => pool.Entries.Any(static entry => entry.Endless))) is { } endless
            ? $"The table '{endless.Id}' has an entry that is 'endless', which only a store can have." : null;

    private static string NoItem(EntityDefinition other) => $"'{other.Id}' is no item, so nobody can drop it.";

    private readonly ConditionalWeakTable<LootTable<EntityDefinition>, StrongBox<string?>> _faultsOfDrops = [];

    /// <summary>Why nobody can drop what a table gives, or null.</summary>
    internal string? FindFaultOfDrop(LootTable<EntityDefinition> table) => _faultsOfDrops.GetValue(table, one => new(FindFaultInDrop(one))).Value;

    private string? FindFaultInDrop(LootTable<EntityDefinition> table) =>
        table.FindCircle() is { Count: > 0 } circle ? $"The loot tables lead in a circle: {string.Join(", ", circle)}."
        : ItemsIn(table).FirstOrDefault(static item => !item.IsItem) is { } other ? NoItem(other)
        : FindReader(table, static role => role is not (FactNames.Owner or Drop.Killer)) is { } reader
            ? $"The table '{reader.Table}' reads the '{reader.Role}', and there is only whoever drops it, without a role, and the '{Drop.Killer}'."
        : FindEndlessIn(table);

    // The roles that a table itself reads. Many draw from the same tables, and each of them is asked.
    private readonly ConditionalWeakTable<LootTable<EntityDefinition>, string[]> _rolesOfTables = [];

    // The first table, of one and of those that it draws from, with a formula that reads a role of this kind.
    private (DefinitionId Table, string Role)? FindReader(LootTable<EntityDefinition> table, Func<string, bool> isWanted)
    {
        foreach (LootTable<EntityDefinition> one in TablesIn(table))
        {
            if (Array.Find(_rolesOfTables.GetValue(one, read => [.. RolesIn(read).SelectMany(static part => part.Roles).Distinct()]), role => isWanted(role)) is { } role)
            {
                return (one.Id, role);
            }
        }
        return null;
    }

    private IEnumerable<(string Path, IReadOnlySet<string> Roles)> RolesIn(LootTable<EntityDefinition> table) =>
        table.Formulas.Select(one => (one.Path, Names.RolesIn(one.Formula))).Concat(table.Conditions.Select(one => (one.Path, Names.RolesIn(one.Condition))));

    private readonly ConditionalWeakTable<LootTable<EntityDefinition>, StrongBox<string?>> _faultsOfHeld = [];

    // Many hold what the same tables give.
    private string? FindFaultOfHeld(LootTable<EntityDefinition> table) => _faultsOfHeld.GetValue(
        table, one => new(one.FindCircle() is { Count: > 0 } circle ? $"The loot tables lead in a circle: {string.Join(", ", circle)}." : FindKillerIn(one))).Value;

    /// <summary>What is wrong with a table that is drawn from while nobody has died and nobody visits a store, or null.</summary>
    internal string? FindKillerIn(LootTable<EntityDefinition> table) =>
        table.FindCircle().Count > 0 ? null
            : FindReader(table, static role => role is Drop.Killer or StoreRule.Visitor) is { } reader
                ? $"The table '{reader.Table}' reads the '{reader.Role}', whom only {(reader.Role == Drop.Killer ? "'drops'" : "a store")} has."
            : FindEndlessIn(table);

    /// <summary>What a table gives in vain where only the first thing that it gives is made, or null.</summary>
    internal static string? FindGivenInVain(LootTable<EntityDefinition> table)
    {
        foreach (LootTable<EntityDefinition> one in TablesIn(table))
        {
            for (int pool = 0; pool < one.Pools.Count; pool++)
            {
                if (one.Pools[pool].Entries.FirstOrDefault(static entry => entry.Amount is { } amount && FindConstant(amount.Most ?? amount.Least) >= 2) is { } several)
                {
                    return $"The table '{one.Id}' gives several of '{several.Item?.Id.Value ?? "what fits"}', and only one is made each time.";
                }
                if (pool < one.Pools.Count - 1 && AlwaysGives(one.Pools[pool]))
                {
                    return $"The table '{one.Id}' always gives something from the pool {pool}, and only the first is made, so its later pools do nothing.";
                }
            }
        }
        return null;
    }

    private static bool AlwaysGives(LootPool<EntityDefinition> pool) =>
        pool is { Chance: null, When: null, Times: null, Entries.Count: > 0 }
        && pool.Entries.All(static entry => entry is { Item: not null, When: null, Amount: null } && (entry.Weight is null || FindConstant(entry.Weight) > 0));

    private static float? FindConstant(Formula formula) =>
        formula.Variables.Count == 0 && formula.Functions.Count == 0 ? formula.Evaluate(NoNames.Instance) : null;

    /// <summary>Finds formulas of a table that read somebody whom the game does not give it.</summary>
    internal IEnumerable<DefinitionFault> Check(LootTable<EntityDefinition> table)
    {
        for (int pool = 0; pool < table.Pools.Count; pool++)
        {
            for (int entry = 0; entry < table.Pools[pool].Entries.Count; entry++)
            {
                if (table.Pools[pool].Entries[entry].Item is { Definition.Projectile: not null } shot)
                {
                    yield return new($"$.pools[{pool}].entries[{entry}].item", $"'{shot.Id}' is shot, so a table cannot give it.");
                }
                if (table.Pools[pool].Entries[entry] is { Piles: not null, Item: { Definition.Stack: 1 } single })
                {
                    yield return new($"$.pools[{pool}].entries[{entry}].piles", $"'{single.Id}' does not stack, so each is a pile already.");
                }
            }
        }
        if (Modifiers is null && table.Formulas.FirstOrDefault(static one => one.Path.EndsWith(".level", StringComparison.Ordinal)).Path is { } level)
        {
            yield return new(level, "An item level needs rarities and modifiers, which the game does not have.");
        }
        foreach ((string path, Formula formula) in table.Formulas.Where(static one => one.Path.EndsWith(".least", StringComparison.Ordinal) || one.Path.EndsWith(".most", StringComparison.Ordinal)))
        {
            if (FindConstant(formula) > LootAmount.Highest)
            {
                yield return new(path, $"The amount '{formula}' is not a number up to {LootAmount.Highest}.");
            }
        }
        foreach ((string path, IReadOnlySet<string> roles) in RolesIn(table))
        {
            if (FindOtherRole(roles) is { } role)
            {
                yield return new(path, $"A loot table reads only whoever holds it, without a role, so there is no '{role}'.");
            }
        }
    }

    /// <summary>Finds what is wrong with <see cref="EntityDefinition.Loot"/>. A definition that others build upon may leave it to them to be an item.</summary>
    internal IEnumerable<(string Path, string Message)> CheckLoot(EntityDefinition definition, IReadOnlySet<DefinitionId> built)
    {
        ItemLoot loot = definition.Loot!;
        if (!definition.IsItem && !built.Contains(definition.Id))
        {
            yield return (".loot", "Only an item is found as loot.");
        }
        if (!(double.IsFinite(loot.Weight) && loot.Weight >= 0))
        {
            yield return (".loot.weight", "A weight is 0 or more.");
        }
        if (loot.Rarity is { } rarity && Modifiers?.FindRarity(rarity) is null)
        {
            yield return (".loot.rarity", $"There is no rarity '{rarity}'.");
        }
    }

    /// <summary>A role that a formula of a table reads and that the game does not give it, or null.</summary>
    internal string? FindOtherRole(Formula formula) => FindOtherRole(Names.RolesIn(formula));

    private string? FindOtherRole(IReadOnlySet<string> roles) =>
        _options.GetLootScope is not null ? null : roles.FirstOrDefault(static role => role is not (FactNames.Owner or Drop.Killer or StoreRule.Visitor));

    /// <summary>Gives each entry that says what an item has to be the items that have the marks for it, and finds those that can give nothing.</summary>
    internal IEnumerable<ContentProblem> FindItemsFor(IReadOnlyList<LootTable<EntityDefinition>> tables, ContentCatalog content)
    {
        List<(EntityDefinition Item, HashSet<DefinitionId> Marks)> items = [.. All.Where(static one => one is { IsItem: true, Loot.Weight: > 0 }).Select(static one => (one, one.Marks.ToHashSet()))];
        HashSet<LootEntry<EntityDefinition>> empty = new(ReferenceEqualityComparer.Instance);
        foreach (LootEntry<EntityDefinition> entry in tables.SelectMany(static table => table.Pools).SelectMany(static pool => pool.Entries))
        {
            if (entry.Fits is not { } fits)
            {
                continue;
            }
            FittingItems found = new([.. items.Where(one => MarkGroups.Fit(fits, one.Marks)).Select(static one => one.Item)], Modifiers);
            entry.Choice = found;
            if (!found.CanGive(entry))
            {
                empty.Add(entry);
            }
        }
        if (empty.Count == 0)
        {
            yield break;
        }
        foreach (FoundValue<LootTable<EntityDefinition>> table in content.FindAll<LootTable<EntityDefinition>>())
        {
            for (int pool = 0; pool < table.Value.Pools.Count; pool++)
            {
                for (int entry = 0; entry < table.Value.Pools[pool].Entries.Count; entry++)
                {
                    if (empty.Contains(table.Value.Pools[pool].Entries[entry]))
                    {
                        yield return table.Problem("No item with 'loot' has a mark of each group and a rarity that the entry can give.", $".pools[{pool}].entries[{entry}].fits");
                    }
                }
            }
        }
    }

    private static IEnumerable<EntityDefinition> ItemsIn(HeldAtStart held) => ItemsIn(held.Item, held.Table);

    private static IEnumerable<EntityDefinition> ItemsIn(DefinitionReference<EntityDefinition>? item, DefinitionReference<LootTable<EntityDefinition>>? table) =>
        item is not null ? [item.Definition] : ItemsIn(table!.Definition);

    private static IEnumerable<EntityDefinition> ItemsIn(LootTable<EntityDefinition> table) =>
        TablesIn(table).SelectMany(static one => one.Pools).SelectMany(static pool => pool.Entries)
            .SelectMany(ItemsIn);

    // What an entry with levels can give is known only when it is drawn, so it is left out.
    private static IEnumerable<EntityDefinition> ItemsIn(LootEntry<EntityDefinition> entry) =>
        entry.Item is { } item ? [item.Definition]
        : entry is { Level: null, Levels: null, Choice: FittingItems fitting } ? fitting.WithoutLevel
        : [];

    // A table and all that it draws from, each once. One that leads in a circle is reported where somebody has it.
    internal static List<LootTable<EntityDefinition>> TablesIn(LootTable<EntityDefinition> first)
    {
        List<LootTable<EntityDefinition>> found = [first];
        for (int index = 0; index < found.Count; index++)
        {
            foreach (LootEntry<EntityDefinition> entry in found[index].Pools.SelectMany(static pool => pool.Entries))
            {
                if (entry.Table is { } next && !found.Exists(one => one.Id == next.Id))
                {
                    found.Add(next.Definition);
                }
            }
        }
        return found;
    }
}
