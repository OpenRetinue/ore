// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Loot;

[TestClass]
public sealed class LootByRequirementTests
{
    private const int Draws = 400;

    private const string Rarities = """
        [{ "id": "normal", "rank": 0, "weight": 6 },
         { "id": "rare", "rank": 1, "weight": 3, "weightPerLuck": 1, "leastItemLevel": 10 },
         { "id": "unique", "rank": 2, "weight": 3, "leastItemLevel": 10, "onlyNamed": true },
         { "id": "odd", "rank": 0, "weight": 0, "onlyNamed": true, "else": "rare" }]
        """;

    // Every name in a formula is the luck here.
    private sealed class Luck(float luck) : IFormulaScope
    {
        public float ValueOf(int variable) => luck;
    }

    private readonly RandomNumbers _random = new(1);
    private LootTable<EntityDefinition> _table = null!;
    private EntityDefinitions _entities = null!;
    private ItemModifiers _modifiers = null!;
    private RuleSchema _schema = null!;

    private string Load(string entry, string rarities = Rarities, string loot = "{}", string luck = "killer.luck", string items = "")
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "luck", "is": 0 }]""",
            ["entities/all.json"] = $$"""
                [{{items}} { "id": "weapon", "marks": ["weapon", "melee"], "loot": { "levels": { "least": 8, "most": 16 } } },
                 { "id": "sword", "inherits": "weapon", "isItem": true, "loot": { "weight": 3 } },
                 { "id": "axe", "inherits": "weapon", "isItem": true },
                 { "id": "dagger", "inherits": "weapon", "isItem": true, "loot": { "levels": 5 } },
                 { "id": "halberd", "inherits": "weapon", "isItem": true, "loot": { "levels": { "least": 20, "most": 30 } } },
                 { "id": "excalibur", "inherits": "weapon", "isItem": true, "loot": { "levels": { "least": 9, "most": 12 }, "rarity": "unique" } },
                 { "id": "key_of_the_boss", "isItem": true, "marks": ["weapon", "melee"] },
                 { "id": "bow", "isItem": true, "marks": ["weapon", "ranged"], "loot": {{loot}} },
                 { "id": "chest", "holds": [{ "table": "found" }] }]
                """,
            ["rarities/all.json"] = rarities,
            ["loot/all.json"] = $$"""[{ "id": "found", "pools": [{ "entries": [{{entry}}] }] }]""",
        });
        setup.Rules.AddItems(new ItemOptions());
        _entities = setup.AddEntities();
        setup.AddAttributes();
        _modifiers = setup.AddModifiers(new ModifierOptions { Luck = luck });
        setup.AddLastStep(() =>
        {
            _table = Assert.ContainsSingle(setup.Content.FindAll<LootTable<EntityDefinition>>()).Value;
            return [];
        });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return string.Join('\n', problems.Select(static problem => $"{problem.JsonPath} {problem.Message}"));
        }
        _schema = schema;
        return "";
    }

    // What many draws give, each item with its rarity and the levels between which it came.
    private Dictionary<string, (int Count, int Least, int Most)> Draw(float luck = 0)
    {
        Dictionary<string, (int Count, int Least, int Most)> found = [];
        List<LootDrop<EntityDefinition>> drops = [];
        for (int draw = 0; draw < Draws; draw++)
        {
            _table.Draw(new Luck(luck), _random, drops);
        }
        foreach (LootDrop<EntityDefinition> drop in drops)
        {
            MadeItem? made = _modifiers.Roll(drop, _random, luck);
            string name = $"{drop.Item.Id} {made?.Rarity}".TrimEnd();
            int level = made?.Level ?? 0;
            (int count, int least, int most) = found.GetValueOrDefault(name, (0, level, level));
            found[name] = (count + 1, Math.Min(least, level), Math.Max(most, level));
        }
        return found;
    }

    [TestMethod]
    [DataRow("""10, "most": 14 }""", "axe normal 10-14, axe rare 10-14, excalibur unique 10-12, sword normal 10-14, sword rare 10-14")]
    [DataRow("""16, "most": 18 }""", "axe normal 16-16, axe rare 16-16, sword normal 16-16, sword rare 16-16")]
    [DataRow("""17, "most": 19 }""", "axe normal 16-16, axe rare 16-16, excalibur unique 12-12, sword normal 16-16, sword rare 16-16")]
    [DataRow("""17, "most": 19 }, "orNearest": "any" """, "axe normal 16-16, axe rare 16-16, excalibur unique 12-12, halberd normal 20-20, halberd rare 20-20, sword normal 16-16, sword rare 16-16")]
    [DataRow("""60, "most": 64 }, "rarity": { "rare": 1 }""", "halberd rare 30-30")]
    [DataRow("""17, "most": 19 }, "orNearest": "none" """, "")]
    [DataRow("""0, "most": 4 }""", "")]
    [DataRow("""12, "most": 12 }, "rarity": { "unique": 1 }""", "excalibur unique 12-12")]
    [DataRow("""15, "most": 16 }, "rarity": { "unique": 1 }""", "axe rare 15-16, sword rare 15-16")]
    [DataRow("""8, "most": 12 }, "rarity": { "odd": 1 }""", "axe normal 8-9, axe rare 10-12, sword normal 8-9, sword rare 10-12")]
    [DataRow("""12, "most": 12 }, "rarity": { "normal": 1 }, "level": 40""", "axe normal 40-40, sword normal 40-40")]
    public void AnEntryGivesWhatHasItsMarksALevelInCommonAndTheRarityThatWasDrawn(string levels, string expected)
    {
        Assert.AreEqual("", Load($$"""{ "fits": [["melee"], ["weapon"]], "levels": { "least": {{levels}} }"""));

        Assert.AreEqual(expected, string.Join(", ", Draw().Select(static one => $"{one.Key} {one.Value.Least}-{one.Value.Most}").Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    public void ItemsComeByTheirWeightsAndRaritiesByTheirsWithLuck()
    {
        Assert.AreEqual("", Load("""{ "fits": [["melee"]], "levels": { "least": 14 } }"""));

        Dictionary<string, (int Count, int Least, int Most)> plain = Draw();
        Assert.AreEqual(Draws * 3 / 4, plain["sword normal"].Count + plain["sword rare"].Count, Draws / 12);
        // The unique ones give way to rare ones, as there are none at this level.
        Assert.AreEqual(Draws / 2, plain["sword rare"].Count + plain["axe rare"].Count, Draws / 12);
        Dictionary<string, (int Count, int Least, int Most)> lucky = Draw(luck: 24);
        Assert.AreEqual(Draws * 30 / 36, lucky["sword rare"].Count + lucky["axe rare"].Count, Draws / 12);
    }

    [TestMethod]
    // One item in four has the level for the rarity, and the others get what is drawn where it is left out.
    [DataRow("""{ "least": 7, "most": 10 }""", 25)]
    [DataRow("""{ "least": 1, "most": 40 }""", 25)]
    [DataRow("""{ "least": 10, "most": 40 }""", 100)]
    [DataRow("""{ "least": 1, "most": 9 }""", 0)]
    public void TheShareOfARarityFollowsTheLevelsOfTheItemsAndNotTheRange(string levels, int percent)
    {
        Assert.AreEqual("", Load(
            $$"""{ "fits": [["gem"]], "levels": {{levels}}, "rarity": { "great": 1 } }""",
            """[{ "id": "small", "rank": 0, "weight": 3 }, { "id": "large", "rank": 1 }, { "id": "unique", "rank": 2, "weight": 0 }, { "id": "great", "rank": 3, "weight": 50, "leastItemLevel": 10, "else": { "drawn": true } }]""",
            items: """
                { "id": "ruby", "isItem": true, "marks": ["gem"], "loot": { "levels": 7 } },
                { "id": "opal", "isItem": true, "marks": ["gem"], "loot": { "levels": 8 } },
                { "id": "jade", "isItem": true, "marks": ["gem"], "loot": { "levels": 9 } },
                { "id": "onyx", "isItem": true, "marks": ["gem"], "loot": { "levels": 10 } },
                """));

        Dictionary<string, int> shares = Draw().GroupBy(static one => one.Key.Split(' ')[1], static one => one.Value.Count).ToDictionary(static one => one.Key, static one => one.Sum());

        int others = Draws * (100 - percent) / 100;
        Assert.AreEqual(Draws - others, shares.GetValueOrDefault("great"), percent is 25 ? Draws / 12 : 0);
        Assert.AreEqual(others / 4, shares.GetValueOrDefault("large"), Draws / 12);
        Assert.AreEqual(others * 3 / 4, shares.GetValueOrDefault("small"), Draws / 12);
    }

    [TestMethod]
    public void AnotherItemTakesThePlaceOfOneThatIsGoneInTheRarityUntilNoneIsLeft()
    {
        Assert.AreEqual("", Load(
            """{ "fits": [["gem"]], "levels": { "least": 5 }, "rarity": { "unique": 1 } }""",
            """[{ "id": "small", "rank": 0 }, { "id": "unique", "rank": 1, "foundOnce": true }]""",
            items: """{ "id": "ruby", "isItem": true, "marks": ["gem"], "loot": {} }, { "id": "opal", "isItem": true, "marks": ["gem"], "loot": {} },"""));
        World world = new(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };

        List<string> found = [];
        for (int chest = 0; chest < 3; chest++)
        {
            EntityId made = world.Create(_entities.Make(new DefinitionId("chest")));
            world.Step();
            List<EntityId> held = [];
            world.View.FindHeld(made, held);
            EntityId item = Assert.ContainsSingle(held);
            Assert.IsTrue(_entities.TryGet(world.View, item, out EntityDefinition? what) & ItemModifiers.TryGetMade(world.View, item, out MadeItem? how));
            found.Add(how!.Rarity == new DefinitionId("unique") ? $"{what!.Id} unique" : $"{how.Rarity}");
        }

        Assert.AreEqual("small", found[2]);
        Assert.AreSequenceEqual(["opal unique", "ruby unique"], found[..2].Order(StringComparer.Ordinal));
    }

    [TestMethod]
    [DataRow(false, 100, 0)]
    [DataRow(true, 2, 98)]
    public void TheOddsForgetWhatIsFoundOnceAfterEachRollOrKeepItThroughAll(bool keepsFound, int unique, int small)
    {
        Assert.AreEqual("", Load(
            """{ "fits": [["gem"]], "levels": { "least": 5 }, "rarity": { "unique": 1 } }""",
            """[{ "id": "small", "rank": 0 }, { "id": "unique", "rank": 1, "foundOnce": true }]""",
            items: """{ "id": "ruby", "isItem": true, "marks": ["gem"], "loot": {} }, { "id": "opal", "isItem": true, "marks": ["gem"], "loot": {} },"""));

        LootOdds odds = LootOdds.Draw(_entities, new("found"), new LootOddsOptions { Rolls = 100, KeepsFound = keepsFound, Values = new Dictionary<string, float> { ["killer.luck"] = 0 } });

        Assert.AreEqual((unique, small), (odds.Rarities.GetValueOrDefault(new("unique")).Count, odds.Rarities.GetValueOrDefault(new("small")).Count));
        Assert.AreEqual((100, new LootLevels(5, 5, 5)), (odds.ModifierCounts[0].Count, odds.Levels));
    }

    [TestMethod]
    public void ItemsOfOneRollThatAreAlikeDoNotMakeTheOddsMoreExact()
    {
        Assert.AreEqual("", Load("""{ "fits": [["melee"]], "levels": { "least": 14 }, "amount": { "least": 2 } }"""));

        LootShare rare = LootOdds.Draw(_entities, new("found"), new LootOddsOptions { Rolls = 10_000, Values = new Dictionary<string, float> { ["killer.luck"] = 0 } }).Rarities[new("rare")];

        Assert.AreEqual(20_000, rare.Of);
        Assert.AreEqual(0.5, rare.Share, 0.02);
        Assert.AreEqual(0.005, rare.StandardError, 0.0001);
    }

    [TestMethod]
    public void TheOddsNameAllThatIsReadAndHasNoValue()
    {
        Assert.AreEqual("", Load("""{ "item": "sword", "level": "3 + luck", "weight": "holds(bow) ? 2 : 1", "when": "luck > 0 or base(luck) > 1" }"""));

        ArgumentException missing = Assert.ThrowsExactly<ArgumentException>(
            () => LootOdds.Draw(_entities, new("found"), new LootOddsOptions { Values = new Dictionary<string, float> { ["luck"] = 1 } }));

        Assert.Contains("'base(luck)', 'holds(bow)', 'killer.luck'.", missing.Message);
    }

    [TestMethod]
    [DataRow("staff")]
    [DataRow("wand")]
    public void AnItemOfItsOwnComesInAListedRarityAlsoBesideAPlainOneOfALowerLevelAndWithoutOne(string mark)
    {
        Assert.AreEqual("", Load($$"""{ "fits": [["{{mark}}"]], "levels": { "least": 4, "most": 6 }, "rarity": { "unique": 1 } }""", items: """
            { "id": "stick", "isItem": true, "marks": ["staff"], "loot": { "levels": 5 } },
            { "id": "wand_of_fire", "isItem": true, "marks": ["staff", "wand"], "loot": { "levels": 6, "rarity": "unique" } },
            """));

        Assert.AreEqual("wand_of_fire unique", Assert.ContainsSingle(Draw()).Key);
    }

    [TestMethod]
    [DataRow("""{ "item": "sword", "level": 14 }""", "sword normal, sword rare")]
    [DataRow("""{ "item": "sword", "level": 14, "rarity": { "unique": 1 } }""", "sword unique")]
    [DataRow("""{ "item": "excalibur", "level": 2 }""", "excalibur unique")]
    [DataRow("""{ "fits": [["ranged"]] }""", "bow")]
    [DataRow("""{ "fits": [["ranged"]], "levels": { "least": 5 } }""", "bow", """[{ "id": "unique", "rank": 2, "onlyNamed": true, "leastItemLevel": 15 }]""")]
    public void ANamedItemHasARarityOnlyForNamedOnesIfItOrTheEntryNamesIt(string entry, string expected, string rarities = Rarities)
    {
        Assert.AreEqual("", Load(entry, rarities));

        Assert.AreEqual(expected, string.Join(", ", Draw().Keys.Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    public void AChestHoldsWhatFitsAlsoWhenTheLuckIsThatOfAKillerWhomItHasNot()
    {
        Assert.AreEqual("", Load("""{ "fits": [["ranged"]], "levels": { "least": 3 }, "amount": { "least": 2 } }"""));
        World world = new(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };

        EntityId chest = world.Create(_entities.Make(new DefinitionId("chest")));
        world.Step();

        List<EntityId> held = [];
        world.View.FindHeld(chest, held);
        Assert.HasCount(2, held);
        Assert.IsTrue(held.TrueForAll(item => ItemModifiers.TryGetMade(world.View, item, out MadeItem? made) && made == new MadeItem(3, new("normal"), [])));
    }

    [TestMethod]
    [DataRow("", "$[0].holds[0].table 'bag' would hold itself, so there would be no end.")]
    [DataRow(""", "levels": { "least": 1, "most": 5 }, "orNearest": "none" """, "")]
    public void ABagThatCanDrawItselfForItsMarksIsAProblemUnlessTheEntryHasLevels(string levels, string problem) =>
        Assert.AreEqual(problem, Load($$"""{ "fits": [["bag"]]{{levels}} }""", items: """
            { "id": "bag", "isItem": true, "marks": ["bag"], "loot": { "levels": 20 }, "holds": [{ "table": "found" }] },
            { "id": "purse", "isItem": true, "marks": ["bag"], "loot": { "levels": 3 } },
            """));

    [TestMethod]
    [DataRow("""{ "fits": [["melee"], ["ranged"]] }""", Rarities, "{}", "luck", ".entries[0].fits No item with 'loot' has a mark of each group")]
    [DataRow("""{ "fits": [["ranged"]], "levels": { "least": 10 }, "rarity": { "unique": 1 } }""", """[{ "id": "unique", "rank": 2, "onlyNamed": true }]""", "{}", "luck", ".entries[0].fits No item with 'loot'")]
    [DataRow("""{ "item": "bow", "fits": [["ranged"]] }""", Rarities, "{}", "luck", "only one of these")]
    [DataRow("""{ "item": "bow", "levels": { "least": 1 } }""", Rarities, "{}", "luck", "Only an entry with 'fits'")]
    [DataRow("""{ "item": "bow" }""", Rarities, """{ "weight": -1 }""", "luck", ".loot.weight A weight is 0 or more.")]
    [DataRow("""{ "item": "bow" }""", Rarities, """{ "rarity": "none" }""", "luck", ".loot.rarity There is no rarity 'none'.")]
    [DataRow("""{ "item": "bow" }""", Rarities, """{ "levels": { "least": 5, "most": 4 } }""", "luck", "'most' is not below 'least'")]
    [DataRow("""{ "item": "bow" }""", Rarities, "{}", "target.luck", "Luck The formula 'target.luck' is wrong")]
    [DataRow("""{ "item": "bow" }""", """[{ "id": "unique", "rank": 1 }, { "id": "rare", "rank": 0, "else": "unique" }]""", "{}", "luck", ".else When 'rare' gives way, the rarities to try lead back to it.")]
    [DataRow("""{ "item": "bow" }""", """[{ "id": "rare", "rank": 0, "else": { "rarity": "rare", "drawn": true } }]""", "{}", "luck", ".else It is the id of a rarity")]
    public void WhatCanNeverGiveAnythingIsAProblem(string entry, string rarities, string loot, string luck, string problem) => Assert.Contains(problem, Load(entry, rarities, loot, luck));
}
