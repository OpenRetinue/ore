// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Defeats;
using Ore.Simulation.Facts;
using Ore.Simulation.Formations;
using Ore.Simulation.Loot;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Stances;
using Ore.Simulation.State;

namespace Ore.Simulation.Definitions;

/// <summary>The setup calls for entities that are made from definitions.</summary>
public static class EntityRules
{
    /// <summary>Adds entities that are created from definitions, the <see cref="LootTable{TItem}"/> that they can hold, and the commands
    /// <c>spawn</c>, such as <c>spawn archer 3 bridge</c>, <c>drop_loot</c>, <c>give_item</c> and <c>take_item</c>. Formulas can ask for <see cref="EntityDefinition.Marks"/> with <c>has_mark(beast)</c> and
    /// <c>wears(heavy)</c>, and for items with <c>holds(rusty_key)</c>, also of a role, as in <c>target.wears(heavy)</c>.
    /// <c>group_holds(...)</c>, <c>group_item_count(...)</c> and <c>group_unworn_count(...)</c> ask about their whole group.</summary>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static EntityDefinitions AddEntities(this GameSetup setup, EntityOptions? options = null) =>
        setup.AddEntities<EntityDefinition>(options);

    /// <inheritdoc cref="AddEntities(GameSetup, EntityOptions?)"/>
    /// <typeparam name="T">The game's own kind of definition.</typeparam>
    public static EntityDefinitions AddEntities<T>(this GameSetup setup, EntityOptions? options = null)
        where T : EntityDefinition
    {
        ArgumentNullException.ThrowIfNull(setup);
        options ??= new EntityOptions();
        EntityDefinitions? definitions = null;
        DefinitionCatalog<T> catalog = setup.Content.AddDefinitions<T>(options.Folder, check: definition => definitions!.Check(definition));
        DefinitionCatalog<LootTable<EntityDefinition>> tables = setup.Content.AddDefinitions<LootTable<EntityDefinition>>(options.LootFolder, optional: true, check: table => definitions!.Check(table));
        setup.Content.AddNamesOf(catalog, static definition => definition.Marks, static id => new Mark(id), static id => $"Nothing has the mark '{id}'.");
        setup.Facts.AddFunction(ActorFunction.Of<Mark>("has_mark", FormulaType.Flag, (world, who, mark) => definitions!.HasMark(world, who, mark.Id) ? 1 : 0));
        setup.Content.AddNamesOf(
            catalog, static definition => definition.IsItem ? [definition.Id, .. definition.Marks] : definition.Marks, static id => new ItemName(id), static id => $"No item is '{id}' or has the mark '{id}'.");
        setup.Facts.AddFunction(ActorFunction.Of<ItemName>("wears", FormulaType.Flag, (world, who, item) => definitions!.Wears(world, who, item.Id) ? 1 : 0));
        setup.Facts.AddFunction(ActorFunction.Of<ItemName>("holds", FormulaType.Flag, (world, who, item) => definitions!.Holds(world, who, item.Id) ? 1 : 0));
        setup.Content.AddNamesOf(
            catalog, static definition => definition.Weapon?.Numbers.Keys.Select(static name => new DefinitionId(name)) ?? [], static id => new WeaponNumberName(id), static id => $"No weapon has a number '{id}', and no '{WeaponNumberBonusRule.Name}' adds to one.",
            others: () => setup.Content.FindAll<WeaponNumberBonus>(nested: true).Select(static one => one.Value.Of));
        // A formula of a command can ask for a name later, when what was found is let go.
        setup.AddLastStep(() =>
        {
            setup.Content.Find(typeof(WeaponNumberName), new("range"));
            return [];
        });
        RuleSchemaBuilder rules = setup.Rules;
        definitions = new EntityDefinitions(
            options, Find, catalog.AddLayers, setup.Facts, rules, rules.States.AddState("entities:definition", 1, RuleForms.Default.DefinitionId));
        setup.Entities = definitions;
        definitions.GetAttributes = () => setup.Attributes;
        definitions.GetAmounts = () => setup.Amounts;
        definitions.GetEquipment = () => setup.Equipment;
        definitions.GetAll = () => catalog.All;
        definitions.GetParents = catalog.ParentsOf;
        definitions.FindTable = FindTable;
        ListKind<DefinitionId> found = rules.States.AddList("items:found-once", 1, RuleForms.Default.DefinitionId, isLasting: true);
        NoteFoundOperation noteFound = new(found);
        rules.AddOperation("items:note-found", noteFound);
        definitions.Found = new FoundOnce(found, noteFound);
        TellLootOperation tellLoot = new();
        rules.AddOperation("entities:tell-loot", tellLoot);
        DrawnItems drawn = new(definitions);
        rules.AddRule("entities:hold-at-start", 1, new HoldAtStartRule(definitions, drawn));
        TellOperation<HeldAgain> givenAgain = new(static told => told.Owner);
        rules.AddOperation("entities:give-again", givenAgain);
        rules.AddRule("entities:hold-again", 1, new HoldAgainRule(definitions, givenAgain));
        rules.AddEngineRule(DropRule.Name, 1, new DropRule(definitions, drawn, tellLoot));
        rules.AddRule("entities:drop-loot", 1, new DropLootRule(drawn, tellLoot, FindTable));
        setup.Facts.AddRole(Drop.Killer);
        rules.AddRule("entities:spawn", 1, new SpawnRule(definitions, options.SpawnWithin));
        rules.ItemNeeds = new ItemNeeds(definitions);
        rules.FindMostInPile = (world, item) => definitions.TryGet(world, item, out EntityDefinition? definition) ? definition.Stack : 1;
        rules.FindAmountOfItem = (world, item) =>
            definitions.TryGet(world, item, out EntityDefinition? definition) && definition.Becomes is { } amount ? definitions.GetAmounts()?[amount.Definition.Id] : null;
        rules.FindCapacity = (world, item) => definitions.TryGet(world, item, out EntityDefinition? definition) ? definition.Use?.Capacity : null;
        rules.FindUse = (world, item) => definitions.TryGet(world, item, out EntityDefinition? definition) ? definition.Use : null;
        rules.GoesBy = definitions.IsOrHasMark;
        rules.AddEngineRule(VanishingRule.Name, 1, new VanishingRule());
        rules.FindRulesOfDeath = definitions.GetRulesOfDeath;
        setup.AddLastStep(() =>
        {
            // A definition that another builds upon may be completed there.
            HashSet<DefinitionId> built = [.. catalog.All.SelectMany(one => catalog.ParentsOf(one.Id))];
            HashSet<T> all = new(catalog.All, ReferenceEqualityComparer.Instance);
            FoundValue<T>[] whole = [.. setup.Content.FindAll<T>().Where(one => !built.Contains(one.Value.Id) && all.Contains(one.Value))];
            return whole.Where(static one => one.Value is { Weapon: not null, IsItem: false, Body: null })
                .Select(static one => one.Problem("Only an item or somebody with a body strikes.", ".weapon"))
                .Concat(whole.Where(static one => one.Value is { WeaponSwings.Count: > 0, Body: null }).Select(static one => one.Problem("Only somebody with a body has swings by name. A weapon has them in 'weapon.swings'.", ".weaponSwings")))
                .Concat(whole.Where(static one => !one.Value.IsItem).SelectMany(
                    static one => one.Value.Rules.Where(static rule => rule.Value is WeaponHarm or WeaponNumberBonus),
                    static (one, rule) => one.Problem("Only an item gives something to the blows that are struck with it.", $".rules.{rule.Key}")))
                .Concat(whole.Where(static one => !one.Value.IsGroup).SelectMany(
                    static one => one.Value.Rules.Where(static rule => rule.Value is Formation or OffersStances or ChoosesStance or CanBeDefeated),
                    static (one, rule) => one.Problem($"Only a group {(rule.Value is Formation ? "has a formation" : rule.Value is OffersStances or ChoosesStance ? "has stances" : "is defeated")}, and this is no group.", $".rules.{rule.Key}")))
                .Concat(whole.Where(static one => one.Value.IsGroup).SelectMany(FindStancesNotOffered));
        });
        setup.AddLastStep(() => EntityDefinitions.FindFaultsOfNamedSwings(setup.Content.FindAll<T>()));
        setup.AddLastStep(() => definitions.FindItemsFor(tables.All, setup.Content));
        setup.AddLastStep(() => setup.Content.FindAll<T>().SelectMany(static one => EntityDefinitions.FindHoldsOfItself(one.Value).Select(fault => one.Problem(fault.Message, fault.Path))));
        setup.AddLastStep(() =>
        {
            HashSet<DefinitionId> built = [.. catalog.All.SelectMany(one => catalog.ParentsOf(one.Id))];
            return setup.Content.FindAll<T>().Where(static one => one.Value.Loot is not null).SelectMany(one => definitions.CheckLoot(one.Value, built).Select(fault => one.Problem(fault.Message, fault.Path)));
        });
        setup.AddLastStep(() => definitions.FindFaultyRules(setup.Content, setup.Report));
        setup.Commands.Add(
            "spawn",
            [CommandParameter.Definition("what", id => Find(id) is { Projectile: null } found ? found : null, "a definition that is not shot"), CommandParameter.Formula("count", least: 1), CommandParameter.Somebody("at")],
            static call => new Attach(
                call.World.Entity, new Spawn(call.GetDefinition<EntityDefinition>("what").Id, (int)MathF.Round(call.GetNumber("count")), call["at"])),
            waits: false);
        new ItemCommands(definitions).AddTo(setup);
        setup.Commands.Add(
            "drop_loot",
            [
                CommandParameter.Definition(
                    "table", id => FindTable(id) is { } table && definitions.FindFaultOfDrop(table) is null ? table : null,
                    $"a loot table that gives only items, leads in no circle and reads no role but '{Drop.Killer}'"),
                CommandParameter.Somebody("at"),
                CommandParameter.Somebody("for").AsOptional(),
            ],
            static call => new Attach(
                call["at"], new DropLoot(call.GetDefinition<LootTable<EntityDefinition>>("table").Id, new WeakId(call.Has("for") ? call["for"] : default))),
            waits: false);
        return definitions;

        static IEnumerable<ContentProblem> FindStancesNotOffered(FoundValue<T> group)
        {
            HashSet<DefinitionId> offered = [.. group.Value.Rules.Values.OfType<OffersStances>().SelectMany(static rule => rule.Of).Select(static stance => stance.Id)];
            return group.Value.Rules.SelectMany(
                rule => rule.Value is ChoosesStance chooses ? chooses.From.Where(choice => !offered.Contains(choice.Stance.Id)) : [],
                (rule, choice) => group.Problem($"The group does not offer the stance '{choice.Stance.Id}'. Add it to 'of' of its 'stances:offered'.", $".rules.{rule.Key}"));
        }

        LootTable<EntityDefinition>? FindTable(DefinitionId id) => tables.TryGet(id, out LootTable<EntityDefinition>? found) ? found : null;

        EntityDefinition? Find(DefinitionId id) => catalog.TryGet(id, out T? found) ? found : null;
    }
}
