// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Content.Tests;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Tests.Items.Modifiers;

[TestClass]
public sealed class ModifierContentTests
{
    private const string Rarities = """
        [{ "id": "normal", "rank": 0, "weight": 8 },
         { "id": "magic", "rank": 1, "weight": 2, "leastItemLevel": 3, "counts": [{ "count": 1, "weight": 1 }, { "count": 2, "weight": 1 }] }]
        """;

    private const string Modifiers = """
        [{ "id": "of_beasts", "slot": "suffix", "fits": [["ring", "armour"]], "levels": { "least": 5, "most": 20 }, "family": "life",
           "rolls": { "amount": { "least": 10, "most": 25, "whole": true } },
           "gives": { "life": { "rule": "attributes:change", "of": "max_life", "add": "roll(amount)" } } },
         { "id": "of_the_bear", "inherits": "of_beasts", "weight": 2, "rarities": ["magic"],
           "gives": { "strength": { "rule": "attributes:change", "of": "strength", "add": 1 } } }]
        """;

    private static (ItemModifiers Modifiers, IReadOnlyList<ContentProblem> Problems) Load(string modifiers = Modifiers, string loot = "[]", string rarities = Rarities)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 100 }, { "id": "strength", "is": 10 }]""",
            ["entities/all.json"] = """[{ "id": "ring", "isItem": true, "marks": ["ring"] }, { "id": "plate", "isItem": true, "marks": ["armour"] }]""",
            ["rarities/all.json"] = rarities,
            ["modifiers/all.json"] = modifiers,
            ["loot/all.json"] = loot,
        });
        setup.Rules.AddItems(new ItemOptions());
        setup.AddEntities();
        setup.AddAttributes();
        ItemModifiers found = setup.AddModifiers();
        return (found, setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems) ? [] : problems);
    }

    [TestMethod]
    public void ModifiersComeFromTheContentAndInheritByName()
    {
        (ItemModifiers modifiers, IReadOnlyList<ContentProblem> problems) = Load();
        Assert.IsEmpty(problems, string.Join('\n', problems));

        Assert.IsTrue(modifiers.Catalog.TryGet(new("of_the_bear"), out ItemModifier<RuleParameters>? bear));
        Assert.AreEqual((ModifierSlot.Suffix, 2.0, "life strength"), (bear.Slot, bear.Weight, string.Join(' ', bear.Gives.Keys.Order(StringComparer.Ordinal))));
        Assert.AreEqual(new ModifierRoll(10, 25, Whole: true), bear.Rolls["amount"]);
        Assert.IsTrue(bear.FitsMarks(new HashSet<DefinitionId> { new("armour") }));
        Assert.AreEqual(2, modifiers.FindRarity(new("magic"))?.Counts.Count);
    }

    [TestMethod]
    public void AnItemFallsToALowerRarityAndHasFewerModifiersWhenFewerFit()
    {
        ItemModifiers modifiers = Load().Modifiers;
        ItemRarity magic = modifiers.FindRarity(new("magic"))!;
        RandomNumbers random = new(1);

        Assert.AreEqual(new MadeItem(2, new("normal"), []), modifiers.Roll([new("ring")], 2, magic, 0, random));
        for (int item = 0; item < 20; item++)
        {
            MadeItem made = modifiers.Roll([new("ring")], 10, magic, 0, random);
            PickedModifier picked = Assert.ContainsSingle(made.Modifiers);
            Assert.AreEqual(new DefinitionId("magic"), made.Rarity);
            Assert.IsTrue(picked.Values["amount"] is >= 10 and <= 25 && picked.Values["amount"] % 1 == 0);
        }
    }

    [TestMethod]
    public void ARarityGivesTheOtherSlotOnlyWhereNothingFitsTheFirst()
    {
        (ItemModifiers modifiers, IReadOnlyList<ContentProblem> problems) = Load(
            """
            [{ "id": "a_suffix", "slot": "suffix", "fits": [["ring", "armour"]] },
             { "id": "prefix", "slot": "prefix", "fits": [["ring"]] },
             { "id": "suffix", "slot": "suffix", "fits": [["ring", "armour"]] }]
            """,
            rarities: """[{ "id": "magic", "rank": 0, "fillsFirst": "prefix", "counts": [{ "count": 1, "weight": 1 }] }]""");
        Assert.IsEmpty(problems, string.Join('\n', problems));
        RandomNumbers random = new(1);

        for (int item = 0; item < 50; item++)
        {
            Assert.AreEqual("prefix", Assert.ContainsSingle(modifiers.Roll([new("ring")], 1, null, 0, random).Modifiers).Modifier.Value);
            Assert.EndsWith("suffix", Assert.ContainsSingle(modifiers.Roll([new("armour")], 1, null, 0, random).Modifiers).Modifier.Value);
            Assert.IsEmpty(modifiers.Roll([], 1, null, 0, random).Modifiers);
        }
    }

    [TestMethod]
    [DataRow("""[{ "id": "a", "slot": "prefix", "weight": -1 }]""", "weight")]
    [DataRow("""[{ "id": "a", "slot": "prefix", "rolls": { "x": { "least": 3, "most": 1 } } }]""", "rolls.x")]
    [DataRow("""[{ "id": "a", "slot": "prefix", "family": "fire", "excludes": ["fire"] }]""", "excludes")]
    [DataRow("""[{ "id": "a", "slot": "prefix", "family": "fire" }, { "id": "b", "slot": "prefix", "excludes": ["fier"] }]""", "excludes")]
    [DataRow("""[{ "id": "a", "slot": "prefix", "rarities": ["legendary"] }]""", "rarities")]
    [DataRow("""[{ "id": "a", "slot": "prefix", "fits": [["wand"]] }]""", "fits")]
    [DataRow("[]", "entries[0].rarity", """[{ "id": "t", "pools": [{ "entries": [{ "item": "ring", "level": 1, "rarity": { "legendary": 1 } }] }] }]""")]
    public void AWrongModifierIsAProblemAtItsPlace(string modifiers, string path, string loot = "[]")
    {
        IReadOnlyList<ContentProblem> problems = Load(modifiers, loot).Problems;
        Assert.HasCount(1, problems, string.Join('\n', problems));
        ContentProblem problem = problems[0];

        Assert.EndsWith(path, problem.JsonPath);
    }
}
