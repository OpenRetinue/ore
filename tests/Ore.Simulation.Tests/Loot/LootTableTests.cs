// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Simulation.Loot;

namespace Ore.Simulation.Tests.Loot;

[TestClass]
public sealed class LootTableTests
{
    private const int Draws = 20_000;

    private static readonly FormulaVariables Variables = new("luck");

    private sealed record Thing(DefinitionId Id) : IDefinition;

    private sealed class Luck(float value) : IFormulaScope
    {
        private readonly float _value = value;

        public float ValueOf(int variable) => _value;
    }

    private static readonly string[] Things = ["key", "gem", "sword", "bow", "junk", "coin", "ring"];

    private readonly RandomNumbers _random = new(1);
    private readonly MemoryContentFiles _files = new();

    [TestMethod]
    public void PoolsAreDrawnByThemselvesAndEntriesByWeight()
    {
        LootTable<Thing> table = Load("""
            [ { "id": "chest", "pools": [
                { "entries": [ { "item": "key" } ] },
                { "chance": 0.25, "entries": [ { "item": "gem" } ] },
                { "entries": [ { "item": "sword", "weight": 3 }, { "item": "bow" }, { "item": "junk", "weight": -5 }, { "weight": 4 } ] } ] } ]
            """);

        Dictionary<string, double> shares = Count(table, luck: 0);

        Assert.AreEqual(1, shares["key"]);
        Assert.AreEqual(0.25, shares["gem"], 0.02);
        Assert.AreEqual(3 / 8.0, shares["sword"], 0.02);
        Assert.AreEqual(1 / 8.0, shares["bow"], 0.02);
        Assert.IsFalse(shares.ContainsKey("junk"));
    }

    [TestMethod]
    public void BothEndsOfAnAmountAreAsLikelyAndNoneIsNoDrop()
    {
        LootTable<Thing> table = Load("""
            [ { "id": "chest", "pools": [ { "entries": [ { "item": "coin", "amount": { "least": -1, "most": 2.9 } } ] } ] } ]
            """);

        int[] counts = new int[3];
        for (int draw = 0; draw < Draws; draw++)
        {
            List<LootDrop<Thing>> drops = Draw(table);
            counts[drops.Count == 0 ? 0 : drops.Single().Amount]++;
            Assert.AreNotEqual(0, drops.Count == 0 ? -1 : drops[0].Amount);
        }

        foreach (int count in counts)
        {
            Assert.AreEqual(1 / 3.0, count / (double)Draws, 0.02);
        }
    }

    [TestMethod]
    public void ATableInAPoolIsDrawnAsOftenAsThePoolSays()
    {
        LootTable<Thing> table = Load("""
            [ { "id": "chest", "pools": [ { "times": { "least": 3 }, "entries": [ { "table": "bag" } ] } ] },
              { "id": "bag", "pools": [ { "entries": [ { "item": "coin" } ] }, { "entries": [ { "item": "gem" } ] } ] } ]
            """);

        AssertNames(["coin", "gem", "coin", "gem", "coin", "gem"], Draw(table).ConvertAll(drop => drop.Item.Id.Value));
    }

    [TestMethod]
    public void LuckChangesChancesWeightsAndAmounts()
    {
        LootTable<Thing> table = Load("""
            [ { "id": "chest", "pools": [
                { "chance": "0.1 + luck * 0.4", "entries": [ { "item": "gem" } ] },
                { "entries": [ { "item": "ring", "weight": "luck" }, { "item": "junk", "weight": "1 - luck" } ] },
                { "entries": [ { "item": "coin", "amount": { "least": "1 + luck" } } ] } ] } ]
            """);

        Dictionary<string, double> without = Count(table, luck: 0);
        Dictionary<string, double> with = Count(table, luck: 1);

        Assert.AreEqual(0.1, without["gem"], 0.02);
        Assert.AreEqual(0.5, with["gem"], 0.02);
        Assert.IsFalse(without.ContainsKey("ring"));
        Assert.IsFalse(with.ContainsKey("junk"));
        Assert.AreEqual((1, 2), (without["coin"], with["coin"]));
    }

    [TestMethod]
    public void WhatAConditionPassesOverCountsAsNotThere()
    {
        LootTable<Thing> table = Load("""
            [ { "id": "chest", "pools": [
                { "when": "luck > 0", "entries": [ { "item": "gem" } ] },
                { "entries": [ { "item": "ring", "when": "luck > 0", "weight": "1 / luck" }, { "item": "junk" } ] },
                { "entries": [ { "item": "coin", "when": "luck < 1" } ] } ] } ]
            """);

        AssertNames(["coin", "junk"], Count(table, luck: 0).Where(static one => one.Value == 1).Select(static one => one.Key).Order(StringComparer.Ordinal));
        Dictionary<string, double> with = Count(table, luck: 1);
        Assert.AreEqual((1, 0.5, false), (with["gem"], Math.Round(with["ring"], 1), with.ContainsKey("coin")));
    }

    [TestMethod]
    public void TablesThatLeadInACircleAreFoundWhenLoadingAndNeverHang()
    {
        LootTable<Thing> chest = Load("""
            [ { "id": "chest", "pools": [ { "entries": [ { "table": "coins" } ] }, { "entries": [ { "table": "coins" }, { "table": "bag" } ] } ] },
              { "id": "coins", "pools": [ { "entries": [ { "item": "coin" } ] } ] },
              { "id": "bag", "pools": [ { "entries": [ { "table": "purse" } ] } ] },
              { "id": "purse", "pools": [ { "entries": [ { "table": "bag" } ] } ] } ]
            """);
        LootTable<Thing> bag = chest.Pools[1].Entries[1].Table!.Definition;

        AssertNames(["chest", "bag", "purse", "bag"], chest.FindCircle().Select(id => id.Value));
        Assert.IsEmpty(chest.Pools[0].Entries[0].Table!.Definition.FindCircle());
        Assert.ThrowsExactly<InvalidOperationException>(() => Draw(bag));
    }

    [TestMethod]
    public void MistakesInContentAreProblemsWhenLoading()
    {
        IReadOnlyList<ContentProblem> problems = LoadAll("""
            [ { "id": "typo", "pools": [ { "entries": [ { "item": "swrod" } ] } ] },
              { "id": "both", "pools": [ { "entries": [ { "item": "sword", "table": "typo" } ] } ] },
              { "id": "amount", "pools": [ { "entries": [ { "table": "typo", "amount": { "least": 2 } } ] } ] },
              { "id": "formula", "pools": [ { "chance": "lukc", "entries": [] } ] } ]
            """, out _);

        Assert.HasCount(4, problems);
    }

    [TestMethod]
    [DataRow("luck - 2", 0f, 0)]
    [DataRow("luck * 1.5", 1f, 1)]
    [DataRow("luck * 9999999999", 1f, int.MaxValue)]
    public void ALevelIsAWholeNumberThatIsNotBelow0(string level, float luck, int drawn)
    {
        LootTable<Thing> table = Load($$"""[ { "id": "chest", "pools": [ { "entries": [ { "item": "sword", "level": "{{level}}" } ] } ] } ]""");

        Assert.AreEqual(drawn, Assert.ContainsSingle(Draw(table, luck)).Level);
    }

    [TestMethod]
    public void AFormulaWithoutAUsableNumberThrows()
    {
        LootTable<Thing> chance = Load("""[ { "id": "chest", "pools": [ { "chance": "1 / luck", "entries": [] } ] } ]""");
        LootTable<Thing> amount = Load("""
            [ { "id": "chest", "pools": [ { "entries": [ { "item": "coin", "amount": { "least": "1 / luck" } } ] } ] } ]
            """);

        Assert.ThrowsExactly<InvalidOperationException>(() => Draw(chance));
        Assert.ThrowsExactly<InvalidOperationException>(() => Draw(amount));
    }

    [TestMethod]
    [DataRow(0f)]
    [DataRow(0.5f)]
    [DataRow(3f)]
    public void ScatteredThingsKeepTheirDistance(float clearRadius)
    {
        const float Spacing = 0.4f;
        Vector3[] places = [.. Enumerable.Range(0, 60).Select(index => LootScatter.GetOffset(index, clearRadius, Spacing, turn: 1))];

        for (int one = 0; one < places.Length; one++)
        {
            Assert.IsGreaterThanOrEqualTo(clearRadius, places[one].Length());
            for (int other = 0; other < one; other++)
            {
                Assert.IsGreaterThanOrEqualTo(Spacing, Vector3.Distance(places[one], places[other]));
            }
        }
        Assert.IsLessThan(clearRadius + (6 * Spacing), places[^1].Length());
    }

    private static void AssertNames(string[] expected, IEnumerable<string> names) => Assert.AreSequenceEqual(expected, names);

    private LootTable<Thing> Load(string tables)
    {
        Assert.IsEmpty(LoadAll(tables, out DefinitionCatalog<LootTable<Thing>> loot));
        return loot[new DefinitionId("chest")];
    }

    private IReadOnlyList<ContentProblem> LoadAll(string tables, out DefinitionCatalog<LootTable<Thing>> loot)
    {
        _files["loot/tables.json"] = tables;
        _files["things/all.json"] = $"[{string.Join(", ", Things.Select(id => $$"""{ "id": "{{id}}" }"""))}]";
        ContentCatalog catalog = new(_files, new ContentReader(converters: [new FormulaJsonConverter(Variables), new ConditionJsonConverter(Variables)]));
        catalog.AddDefinitions<Thing>("things");
        loot = catalog.AddDefinitions<LootTable<Thing>>("loot");
        return catalog.Load();
    }

    private List<LootDrop<Thing>> Draw(LootTable<Thing> table, float luck = 0)
    {
        List<LootDrop<Thing>> drops = [];
        table.Draw(new Luck(luck), _random, drops);
        return drops;
    }

    // How many of each there are in one draw, on average.
    private Dictionary<string, double> Count(LootTable<Thing> table, float luck)
    {
        Dictionary<string, double> counts = [];
        for (int draw = 0; draw < Draws; draw++)
        {
            foreach ((Thing item, int amount) in Draw(table, luck))
            {
                counts[item.Id.Value] = counts.GetValueOrDefault(item.Id.Value) + amount;
            }
        }
        return counts.ToDictionary(count => count.Key, count => count.Value / Draws);
    }
}
