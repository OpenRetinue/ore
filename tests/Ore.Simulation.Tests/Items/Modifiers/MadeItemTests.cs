// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Text.Json;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Items.Modifiers;

[TestClass]
public sealed class MadeItemTests
{
    private const string Modifiers = """
        [{ "id": "of_beasts", "slot": "suffix", "fits": [["ring"]], "family": "life",
           "rolls": { "amount": { "least": 10, "most": 25, "whole": true } },
           "gives": { "life": { "rule": "attributes:change", "of": "max_life", "add": "roll(amount)" } } },
         { "id": "of_the_bear", "inherits": "of_beasts", "gives": { "strength": { "rule": "attributes:change", "of": "strength", "add": 1 } } }]
        """;

    private static readonly SlotSet Finger = SlotSet.Of(1);
    private static readonly MadeItem Made = new(10, new("magic"), [new PickedModifier(new("of_the_bear"), new Dictionary<string, float> { ["amount"] = 17 })]);

    private sealed record Game(RuleSchema Schema, GameAttributes Attributes, ItemModifiers Modifiers, EntityDefinitions Entities);

    private static Game Build(string modifiers = Modifiers, string hero = """{ "id": "hero", "learns": true }""", string skill = "", int weight = 1)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = $$"""[{ "id": "max_life", "is": 100 }, { "id": "strength", "is": 10 }{{skill}}]""",
            ["entities/all.json"] = $$"""[{{hero}}, { "id": "ring", "isItem": true, "marks": ["ring"] }]""",
            ["loot/all.json"] = $$"""[{ "id": "pocket", "pools": [{ "entries": [{ "item": "ring", "level": "3 * 4", "rarity": { "magic": {{weight}} } }] }] }]""",
            ["rarities/all.json"] = """[{ "id": "magic", "rank": 1 }]""",
            ["modifiers/all.json"] = modifiers,
        });
        setup.Rules.AddItems(new ItemOptions());
        EntityDefinitions entities = setup.AddEntities();
        GameAttributes attributes = setup.AddAttributes();
        ItemModifiers found = setup.AddModifiers();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        return new Game(schema, attributes, found, entities);
    }

    private static (World World, EntityId Hero, EntityId Ring) Start(Game game)
    {
        World world = new(game.Schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true, ChecksKeptValues = true };
        EntityId hero = world.Create(game.Entities.Make(new DefinitionId("hero")));
        NewEntity ring = game.Modifiers.Make(game.Entities, game.Entities.Find(new("ring"))!, Made);
        EntityId item = world.Create(ring with { Item = new NewItem(hero, Finger) });
        world.Step();
        return (world, hero, item);
    }

    private static string Values(Game game, World world, EntityId hero) =>
        $"{game.Attributes.Get(world.View, hero, game.Attributes[new("max_life")])} {game.Attributes.Get(world.View, hero, game.Attributes[new("strength")])}";

    private static World Reload(World world, Game game)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        World loaded = World.Load(game.Schema, json.ToArray());
        loaded.ThrowsOnRuleError = true;
        loaded.Step();
        return loaded;
    }

    [TestMethod]
    public void WhatAnItemWasMadeWithCountsForItsWearerAndStaysThroughAReload()
    {
        Game game = Build();
        (World world, EntityId hero, EntityId ring) = Start(game);
        Assert.AreEqual("117 11", Values(game, world, hero));

        world = Reload(world, game);

        Assert.IsTrue(ItemModifiers.TryGetMade(world.View, ring, out MadeItem? made));
        Assert.AreEqual(Made, made);
        Assert.AreEqual("117 11", Values(game, world, hero));
    }

    [TestMethod]
    public void AnItemWithoutARarityStaysSoThroughAReload()
    {
        Game game = Build();
        (World world, EntityId hero, EntityId ring) = Start(game);
        foreach ((MadeItem made, string values) in (IEnumerable<(MadeItem, string)>)[(Made with { Rarity = null }, "117 11"), (new MadeItem(0, Rarity: null, []), "100 10")])
        {
            Assert.IsTrue(world.TryRequest(game.Modifiers.Change, new ChangeMadeItem(ring, made), out _, out Refusal? refusal), refusal?.Reason);

            world = Reload(world, game);

            Assert.IsTrue(ItemModifiers.TryGetMade(world.View, ring, out MadeItem? kept));
            Assert.AreEqual(made, kept);
            Assert.AreEqual(values, Values(game, world, hero));
        }
    }

    [TestMethod]
    public void WhatAnItemWasMadeWithCountsAsIfItWasWornForTheFirstTime()
    {
        Game game = Build();
        (World world, EntityId hero, _) = Start(game);
        EntityId other = world.Create(game.Modifiers.Make(game.Entities, game.Entities.Find(new("ring"))!, Made) with { Item = new NewItem(hero) });
        world.Step();
        ItemMove[] moves = [new(other, hero, hero) { Slots = SlotSet.Of(2) }];

        Assert.AreEqual("134 12", world.View.AsIf(new AsIf { Moves = moves }, _ => Values(game, world, hero)));
        Assert.AreEqual("117 11", Values(game, world, hero));
    }

    // Without a layout, slots go by their numbers.
    [TestMethod]
    public void WhatAnItemWasMadeWithCountsAgainFromARecord()
    {
        Game game = Build();
        (World world, EntityId hero, _) = Start(game);

        EntityId again = world.Create(game.Entities.Make(game.Entities.TakeRecord(world.View, hero)));
        world.Step();

        Assert.AreEqual("117 11", Values(game, world, again));
    }

    [TestMethod]
    public void ASkillWithTheNameOfAModifierIsNotGivenByIt()
    {
        Game game = Build(skill: """, { "id": "of_the_bear", "is": 0, "gives": [{ "rule": "attributes:change", "of": "strength", "add": 5 }] }""");
        (World world, EntityId hero, _) = Start(game);

        Assert.AreEqual("117 11", Values(game, world, hero));
    }

    [TestMethod]
    [DataRow(1, "magic")]
    [DataRow(0, null)]
    public void AnItemFromALootTableIsMadeWithItsLevelAndRarity(int weight, string? rarity)
    {
        Game game = Build(hero: """{ "id": "hero", "learns": true, "holds": [{ "table": "pocket" }] }""", weight: weight);
        World world = new(game.Schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        EntityId hero = world.Create(game.Entities.Make(new DefinitionId("hero")));
        world.Step();

        List<EntityId> held = [];
        world.View.FindHeld(hero, held);
        EntityId ring = Assert.ContainsSingle(held);
        Assert.IsTrue(ItemModifiers.TryGetMade(world.View, ring, out MadeItem? made));
        Assert.AreEqual((12, rarity), (made.Level, made.Rarity?.Value));
    }
}
