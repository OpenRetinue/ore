// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Tests;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Setup;

namespace Ore.Narrative.Tests.ProgrammingPages;

/// <summary>The odds of a loot table in docs/programming/setup.md, with the table of docs/content/loot.md.</summary>
[TestClass]
public sealed class SetupPageTests
{
    [TestMethod]
    public void TheOddsOfATableAreThoseThatItsWeightsGive()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "level", "is": 1 }]""",
            ["entities/all.json"] = """
                [{ "id": "coin", "isItem": true, "stack": 4 }, { "id": "sword", "isItem": true, "marks": ["weapon"] }, { "id": "bow", "isItem": true, "marks": ["weapon"] },
                 { "id": "ruby", "isItem": true }, { "id": "opal", "isItem": true }]
                """,
            ["loot/all.json"] = """
                [{ "id": "bandit", "pools": [
                  { "entries": [{ "item": "coin", "amount": { "least": 3, "most": "5 + level" } }] },
                  { "chance": 0.25, "entries": [{ "item": "sword", "weight": 3 }, { "item": "bow" }, { "table": "gems" }] }] },
                 { "id": "gems", "pools": [{ "entries": [{ "item": "ruby" }, { "item": "opal", "weight": 0 }] }] }]
                """,
        });
        setup.AddAttributes();
        setup.Rules.AddItems(new ItemOptions());
        EntityDefinitions entities = setup.AddEntities();
        Assert.IsTrue(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));

        LootOdds odds = LootOdds.Draw(entities, new("bandit"), new LootOddsOptions
        {
            Rolls = 100_000,
            Values = new Dictionary<string, float> { ["level"] = 5 },
        });
        Console.WriteLine(odds.ToText());

        LootShare swords = odds.OfItem(new("sword")).Rolls;
        Assert.AreEqual(0.15, swords.Share, 4 * swords.StandardError);

        LootFound coins = odds.OfItem(new("coin"));
        Assert.AreEqual((1, 3, 10), (coins.Rolls.Share, coins.Least, coins.Most));
        Assert.AreEqual(6.5, coins.Mean, 0.03);
        LootShare weapons = odds.OfMark(new("weapon")).Rolls;
        Assert.AreEqual(0.2, weapons.Share, 4 * weapons.StandardError);
        Assert.AreEqual(new DefinitionId("opal"), Assert.ContainsSingle(odds.Never));
        Assert.AreEqual((0, 0), (odds.Nothing.Count, odds.OfItem(new("opal")).Rolls.Count));
        Assert.ThrowsExactly<ArgumentException>(() => odds.OfItem(new("sowrd")));
    }
}
