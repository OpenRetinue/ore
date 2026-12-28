// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Items.Modifiers;

[TestClass]
public sealed class NamedItemTests
{
    private const string Made = """ { "level": 12, "rarity": "unique", "modifiers": { "of_beasts": { "life": 40 }, "sharp": { "edge": { "least": 5, "most": 6 } } } } """;

    private EntityDefinitions _entities = null!;
    private GameAttributes _attributes = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;

    private string Load(string made = Made, string entry = """{ "item": "oathkeeper", "level": 3 }""", string more = "", bool foundOnce = false)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 100 }]""",
            ["entities/all.json"] = $$"""
                [{ "id": "sword", "isItem": true, "marks": ["sword"] },
                 { "id": "oathkeeper", "inherits": "sword", "made": {{made}} },
                 { "id": "hero", "holds": [{ "item": "oathkeeper" }] },
                 { "id": "chest", "holds": [{ "table": "found" }] } {{more}}]
                """,
            ["rarities/all.json"] = $$"""[{ "id": "plain", "rank": 0 }, { "id": "unique", "rank": 1, "weight": 0, "onlyNamed": true, "mostPrefixes": 2, "foundOnce": {{(foundOnce ? "true" : "false")}} }]""",
            ["modifiers/all.json"] = """
                [{ "id": "of_beasts", "slot": "suffix", "levels": 50, "fits": [["armour"]], "family": "life", "rolls": { "life": { "least": 1, "most": 9, "whole": true } },
                   "gives": { "life": { "rule": "attributes:change", "of": "max_life", "add": "roll(life)" } } },
                 { "id": "of_bears", "slot": "suffix", "family": "life" },
                 { "id": "of_kings", "slot": "suffix" },
                 { "id": "sharp", "slot": "prefix", "weight": 0, "rolls": { "edge": { "least": 1, "most": 2 }, "point": { "least": 1, "most": 2 } } }]
                """,
            ["entities/plate.json"] = """[{ "id": "plate", "isItem": true, "marks": ["armour"] }]""",
            ["loot/all.json"] = $$"""[{ "id": "found", "pools": [{ "entries": [{{entry}}] }] }]""",
        });
        setup.Rules.AddItems(new ItemOptions());
        _entities = setup.AddEntities();
        _attributes = setup.AddAttributes();
        setup.AddModifiers();
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return string.Join('\n', problems.Select(static problem => $"{problem.JsonPath} {problem.Message}"));
        }
        _schema = schema;
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true, ChecksKeptValues = true };
        return "";
    }

    private EntityId Make(string what) => _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(default)));

    private MadeItem MadeOf(EntityId item) => ItemModifiers.TryGetMade(_world.View, item, out MadeItem? made) ? made : throw new AssertFailedException("It was made with nothing.");

    private EntityId HeldBy(EntityId holder) => Assert.ContainsSingle(AllHeldBy(holder));

    private List<EntityId> AllHeldBy(EntityId holder)
    {
        List<EntityId> held = [];
        _world.View.FindHeld(holder, held);
        return held;
    }

    // The rarities of what is in a chest that is made now, once for each.
    private string OpenChest()
    {
        EntityId chest = Make("chest");
        _world.Step();
        return string.Join(' ', AllHeldBy(chest).Select(item => MadeOf(item).Rarity));
    }

    [TestMethod]
    public void ANamedItemHasItsModifiersHoweverItIsCreated()
    {
        Assert.AreEqual("", Load());
        (EntityId lying, EntityId hero, EntityId chest) = (Make("oathkeeper"), Make("hero"), Make("chest"));

        _world.Step();
        EntityId drawn = HeldBy(chest);
        EntityId worn = _world.Create(_entities.Make(new DefinitionId("oathkeeper")) with { Item = new NewItem(chest, SlotSet.Of(1)) });
        _world.Step();

        foreach (EntityId sword in new[] { lying, worn, drawn, HeldBy(hero) })
        {
            MadeItem made = MadeOf(sword);
            Assert.AreEqual((12, new DefinitionId("unique"), "of_beasts sharp"), (made.Level, made.Rarity, string.Join(' ', made.Modifiers.Select(static one => one.Modifier))));
            Assert.AreEqual(40, made.Modifiers[0].Values["life"]);
            Assert.IsTrue(made.Modifiers[1].Values["edge"] is >= 5 and <= 6 && made.Modifiers[1].Values["point"] is >= 1 and <= 2);
        }
        Assert.AreEqual(140, _attributes.Get(_world.View, chest, _attributes[new("max_life")]));
    }

    [TestMethod]
    public void AnEntryAddsModifiersToThoseOfTheItemAndReplacesThem()
    {
        Assert.AreEqual("", Load(
            """{ "modifiers": { "sharp": { "edge": 7 } } }""", """{ "item": "oathkeeper", "level": 3, "rarity": { "plain": 1 }, "modifiers": { "sharp": { "edge": 9 }, "of_beasts": {} } }"""));
        EntityId chest = Make("chest");

        _world.Step();

        MadeItem made = MadeOf(HeldBy(chest));
        Assert.AreEqual((3, new DefinitionId("plain"), "sharp of_beasts", 9f), (made.Level, made.Rarity, string.Join(' ', made.Modifiers.Select(static one => one.Modifier)), made.Modifiers[0].Values["edge"]));
    }

    [TestMethod]
    public void AnItemThatIsMadeWithARarityIsFoundByThatOneAlone()
    {
        const string Blade = """, { "id": "blade", "inherits": "oathkeeper", "marks": ["blade"], "loot": { } }""";
        Assert.AreEqual("", Load(entry: """{ "fits": [["blade"]], "level": 3, "rarity": { "unique": 1 } }""", more: Blade));
        EntityId chest = Make("chest");
        _world.Step();
        Assert.AreEqual(new DefinitionId("unique"), MadeOf(HeldBy(chest)).Rarity);

        Assert.Contains("fits", Load(entry: """{ "fits": [["blade"]], "level": 3, "rarity": { "plain": 1 } }""", more: Blade));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhatIsFoundOnceInAGameIsNotFoundAgain(bool isWholeSave)
    {
        const string More = """, { "id": "blade", "inherits": "oathkeeper", "marks": ["blade"], "loot": { } }, { "id": "knife", "isItem": true, "marks": ["blade"], "loot": { } }""";
        Assert.AreEqual("", Load(entry: """{ "fits": [["blade"]], "level": 3, "amount": { "least": 2, "most": 2 }, "rarity": { "unique": 1 } }""", more: More, foundOnce: true));

        // Both draw before either is remembered.
        (EntityId first, EntityId second) = (Make("chest"), Make("chest"));
        _world.Step();
        Assert.AreEqual(("unique", "plain plain"), (MadeOf(HeldBy(first)).Rarity.ToString(), string.Join(' ', AllHeldBy(second).Select(item => MadeOf(item).Rarity))));

        _world.Events.Deliver();
        _world = isWholeSave ? World.Load(_schema, Snapshot()) : WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson()).CreateWorld(_schema);

        Assert.AreEqual("plain plain", OpenChest());
    }

    private byte[] Snapshot()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }

    [TestMethod]
    [DataRow("oathkeeper", "", "unique", "")]
    [DataRow("sword", """, "rarity": { "unique": 1 }""", "unique plain", "plain plain")]
    public void AnItemThatATableNamesIsFoundOnceToo(string item, string members, string first, string second)
    {
        Assert.AreEqual("", Load(entry: $$"""{ "item": "{{item}}", "level": 3, "amount": { "least": 2, "most": 2 } {{members}} }""", foundOnce: true));

        Assert.AreEqual((first, second), (OpenChest(), OpenChest()));
    }

    [TestMethod]
    public void WhatIsGivenByNameIsFoundToo()
    {
        Assert.AreEqual("", Load(foundOnce: true));
        EntityId hero = Make("hero");
        _world.Step();

        Assert.AreEqual(("unique", ""), (MadeOf(HeldBy(hero)).Rarity.ToString(), OpenChest()));
    }

    [TestMethod]
    [DataRow("""{ "modifiers": { "blunt": {} } }""", ".made.modifiers.blunt There is no modifier 'blunt'.")]
    [DataRow("""{ "modifiers": { "sharp": { "weight": 1 } } }""", ".made.modifiers.sharp.weight The modifier 'sharp' does not roll 'weight'.")]
    [DataRow("""{ "modifiers": { "sharp": { "edge": { "least": 2, "most": 1 } } } }""", ".made.modifiers.sharp.edge A roll goes from")]
    [DataRow("""{ "modifiers": { "of_beasts": { "life": 1.5 } } }""", "in whole numbers")]
    [DataRow("""{ "modifiers": { "of_beasts": {}, "of_bears": {} } }""", ".made.modifiers 'of_beasts' and 'of_bears' keep each other away")]
    [DataRow("""{ "rarity": "unique", "modifiers": { "of_beasts": {}, "of_kings": {} } }""", ".made.modifiers There are 0 prefixes and 2 suffixes")]
    [DataRow("""{ "rarity": "odd" }""", ".made.rarity There is no rarity 'odd'.")]
    [DataRow("""{ "rarity": "unique" }, "loot": { "rarity": "plain" }""", ".made.rarity Its 'loot' says 'plain'.")]
    [DataRow("""{ "level": 1 }, "stack": 5""", ".made What stacks")]
    [DataRow(Made, ".entries[0].rarity 'oathkeeper' is always 'unique', and never 'plain'.", """{ "item": "oathkeeper", "level": 3, "rarity": { "plain": 1 } }""")]
    [DataRow(Made, ".entries[0].modifiers 'of_beasts' and 'of_bears' keep", """{ "item": "oathkeeper", "level": 3, "modifiers": { "of_bears": {} } }""")]
    [DataRow(Made, "Modifiers need the level", """{ "item": "oathkeeper", "modifiers": { "of_bears": {} } }""")]
    public void WhatAnItemCannotBeMadeWithIsAProblem(string made, string problem, string entry = """{ "item": "oathkeeper", "level": 3 }""") =>
        Assert.Contains(problem, Load(made, entry));
}
