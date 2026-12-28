// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>The setup call for the rarities and modifiers of items.</summary>
public static class ModifierRules
{
    /// <summary>Adds rarities and modifiers of items from the content. A modifier fits an item by the marks of its definition, and a
    /// definition can inherit from another one as everywhere.</summary>
    public static ItemModifiers AddModifiers(this GameSetup setup, ModifierOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        options ??= new ModifierOptions();
        DefinitionCatalog<ItemRarity> rarities = setup.Content.AddDefinitions<ItemRarity>(options.RarityFolder, optional: true, check: ItemModifiers.Check);
        DefinitionCatalog<ItemModifier<RuleParameters>> modifiers =
            setup.Content.AddDefinitions<ItemModifier<RuleParameters>>(options.Folder, optional: true, check: ItemModifiers.Check);
        ItemModifiers found = new(() => rarities.All, () => modifiers.All, () => setup.Entities)
        {
            GetCurrentRarity = rarities.CurrentIdOf,
            BringBack = picked => modifiers.WithCurrentIds(picked, static one => one.Modifier, static (one, id) => one with { Modifier = id }),
        };
        setup.Rules.AddRule(MadeItemRule.Name, 1, new MadeItemRule());
        setup.Rules.AddRule("items:make", 1, new MakeItemRule(found, () => setup.Entities));
        setup.Rules.AddOperation("items:change-made", found.Change);
        ModifierCommands.AddTo(setup, found);
        setup.Content.AddNamesOf(
            modifiers, static modifier => modifier.Rolls.Keys.Select(static name => new DefinitionId(name)), static id => new Roll(id),
            static id => $"No modifier rolls '{id}'.");
        setup.Facts.AddFunction(GameFunction.Of<Roll>("roll", FormulaType.Number, (scope, roll) => found.Read(scope, roll.Id.Value)));
        setup.Rules.AddLoadCheck(found.CheckFit);
        setup.AddFirstStep(() =>
        {
            setup.Rules.RuleGivers = new ModifierGivers(setup.Rules.RuleGivers, found);
            if (setup.Entities is { } entities)
            {
                entities.Modifiers = found;
            }
        });
        setup.AddLastStep(() => [.. ReadLuck(setup, found, options.Luck), .. FindFaults(setup, rarities, found)]);
        return found;
    }

    private static IEnumerable<ContentProblem> ReadLuck(GameSetup setup, ItemModifiers modifiers, string? luck)
    {
        if (luck is null || setup.Entities is not { } entities)
        {
            return [];
        }
        string? fault = null;
        try
        {
            Formula read = entities.Names.Read(luck);
            fault = entities.FindOtherRole(read) is { } role ? $"A loot table reads only whoever holds it and the '{Drop.Killer}', so there is no '{role}'." : null;
            modifiers.Luck = read;
        }
        catch (FormatException wrong)
        {
            fault = wrong.Message;
        }
        return fault is null ? [] : [new ContentProblem { Path = nameof(ModifierOptions), JsonPath = nameof(ModifierOptions.Luck), Code = ContentErrors.Invalid, Message = fault }];
    }

    private static IEnumerable<ContentProblem> FindFaults(GameSetup setup, DefinitionCatalog<ItemRarity> rarities, ItemModifiers modifiers)
    {
        HashSet<DefinitionId> marks = setup.Entities is { } entities ? [.. entities.All.SelectMany(static definition => definition.Marks)] : [];
        foreach (FoundValue<LootTable<EntityDefinition>> table in setup.Entities is null ? [] : setup.Content.FindAll<LootTable<EntityDefinition>>())
        {
            for (int pool = 0; pool < table.Value.Pools.Count; pool++)
            {
                for (int entry = 0; entry < table.Value.Pools[pool].Entries.Count; entry++)
                {
                    foreach ((string path, string message) in FindFaults(table.Value.Pools[pool].Entries[entry], modifiers))
                    {
                        yield return table.Problem(message, $".pools[{pool}].entries[{entry}].{path}");
                    }
                }
            }
        }
        foreach (FoundValue<EntityDefinition> found in setup.Content.FindAll<EntityDefinition>().Where(static one => one.Value.Made is not null))
        {
            foreach ((string path, string message) in FindFaults(found.Value, modifiers, isBuiltUpon: setup.Entities?.IsBuiltUpon(found.Value.Id) == true))
            {
                yield return found.Problem(message, path);
            }
        }
        foreach (FoundValue<ItemRarity> found in setup.Content.FindAll<ItemRarity>())
        {
            if (found.Value.Else is { } other && !rarities.TryGet(other, out _))
            {
                yield return found.Problem($"There is no rarity '{other}'.", ".else");
            }
            else if (LeadsBack(rarities.All, found.Value))
            {
                yield return found.Problem($"When nothing of '{found.Value.Id}' fits, the rarities to try lead back to it.", ".else");
            }
        }
        IReadOnlyList<FoundValue<ItemModifier<RuleParameters>>> all = setup.Content.FindAll<ItemModifier<RuleParameters>>();
        HashSet<string> families = [.. all.Select(static one => one.Value.Family).OfType<string>()];
        foreach (FoundValue<ItemModifier<RuleParameters>> found in all)
        {
            ItemModifier<RuleParameters> modifier = found.Value;
            if (modifier.Rarities.FirstOrDefault(id => !rarities.TryGet(id, out _)) is { } rarity && rarity != default)
            {
                yield return found.Problem($"There is no rarity '{rarity}'.", ".rarities");
            }
            if (modifier.Excludes.FirstOrDefault(family => !families.Contains(family)) is { } stranger)
            {
                yield return found.Problem($"No modifier is of the family '{stranger}', so there is nothing to keep away.", ".excludes");
            }
            if (setup.Entities is not null && modifier.Fits.SelectMany(static group => group).FirstOrDefault(mark => !marks.Contains(mark)) is { } mark
                && mark != default)
            {
                yield return found.Problem($"Nothing has the mark '{mark}'.", ".fits");
            }
        }
    }

    // A definition that others build upon may leave it to them to be an item.
    private static IEnumerable<(string Path, string Message)> FindFaults(EntityDefinition definition, ItemModifiers modifiers, bool isBuiltUpon)
    {
        ItemMaking made = definition.Made!;
        if (!definition.IsItem && !isBuiltUpon)
        {
            yield return (".made", "Only an item is made with something.");
        }
        if (definition.Stack > 1)
        {
            yield return (".made", "What stacks is made with nothing, so that each is like the others.");
        }
        if (made.Level < 0)
        {
            yield return (".made.level", "A level is 0 or more.");
        }
        if (made.Rarity is { } rarity && modifiers.FindRarity(rarity) is null)
        {
            yield return (".made.rarity", $"There is no rarity '{rarity}'.");
        }
        if (made.Rarity is { } own && definition.Loot?.Rarity is { } other && own != other)
        {
            yield return (".made.rarity", $"Its 'loot' says '{other}'.");
        }
        foreach ((string path, string message) in modifiers.CheckNamed(made.Modifiers))
        {
            yield return ($".made.modifiers.{path}", message);
        }
        if (modifiers.FindClash(made.Modifiers.Keys, definition.OnlyRarity is { } only ? [only] : null) is { } clash)
        {
            yield return (".made.modifiers", clash);
        }
    }

    private static IEnumerable<(string Path, string Message)> FindFaults(LootEntry<EntityDefinition> entry, ItemModifiers modifiers)
    {
        if (entry.Rarity?.Keys.FirstOrDefault(id => modifiers.FindRarity(new(id)) is null) is { } missing)
        {
            yield return ("rarity", $"There is no rarity '{missing}'.");
        }
        EntityDefinition? item = entry.Item is { } named && named.TryGet(out EntityDefinition? found) ? found : null;
        if (item?.OnlyRarity is { } only && entry.Rarity?.FirstOrDefault(one => one.Value > 0 && one.Key != only.Value).Key is { } other)
        {
            yield return ("rarity", $"'{item.Id}' is always '{only}', and never '{other}'.");
        }
        if (entry.Modifiers is not { } always)
        {
            yield break;
        }
        foreach ((string path, string message) in modifiers.CheckNamed(always))
        {
            yield return ($"modifiers.{path}", message);
        }
        IReadOnlyList<DefinitionId>? possible = item?.OnlyRarity is { } its ? [its]
            : entry.Rarity is { } listed ? [.. listed.Where(static one => one.Value > 0).Select(static one => new DefinitionId(one.Key))] : null;
        if (modifiers.FindClash(ItemModifiers.Merge(item?.Made?.Modifiers, always).Keys, possible) is { } clash)
        {
            yield return ("modifiers", clash);
        }
    }

    private static bool LeadsBack(IReadOnlyList<ItemRarity> rarities, ItemRarity first)
    {
        ItemRarity? next = RarityChoice.Next(rarities, first);
        for (int left = rarities.Count; left > 0 && next is not null && next.Id != first.Id; left--)
        {
            next = RarityChoice.Next(rarities, next);
        }
        return next?.Id == first.Id;
    }
}
