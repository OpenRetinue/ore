// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.ProgrammingPages;

/// <summary>The tooltip of docs/programming/world.md.</summary>
[TestClass]
public sealed class TooltipTests
{
    [TestMethod]
    public void ATooltipShowsWhatAnAbilityDoesAlsoWithAnItemThatIsNotWorn()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 40 }]""",
            ["equipment/all.json"] = """[{ "id": "human", "slots": { "main": "hand", "top": "head" } }]""",
            ["items/hands.json"] = """{ "hands": "hand", "grips": ["blade"], "strikes": ["blade"], "fallback": "none" }""",
            ["entities/all.json"] = """
                [{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "sword", "worn": true }, { "item": "axe" }] },
                 { "id": "sword", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "weapon": { "harm": [{ "least": 4, "most": 8 }], "criticalChance": 0.5 } },
                 { "id": "axe", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "itemSet": "wolf", "weapon": { "harm": [{ "least": 10, "most": 14 }] } },
                 { "id": "helmet", "isItem": true, "itemSet": "wolf", "takes": { "head": 1 } }]
                """,
            ["item_sets/all.json"] = """[{ "id": "wolf" }]""",
            ["abilities/all.json"] = """[{ "id": "slash", "targets": "enemy", "range": { "most": 2 }, "windUp": 0.5, "recovery": 1, "do": [{ "strike": {} }] }]""",
        });
        Life life = setup.Rules.AddLife(setup.AddAttributes().AsValue<FullLife>("max_life", question => question.Of));
        setup.Rules.AddItems(new ItemOptions());
        setup.Rules.AddMovement(new MovementOptions
        {
            AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
            Walks = new WalkSettings
            {
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.8f,
                NearGoalSeconds = 1,
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 4,
                BlockedSeconds = 10,
            },
        });
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [life.WithFull()] });
        Equipment equipment = setup.AddEquipment(entities);
        setup.AddHands(entities);
        ItemSets itemSets = setup.AddItemSets();
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = setup.Rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }),
            Entities = entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = static (_, one, other) => one != other },
        });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        World world = new(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        EntityId hero = world.Create(entities.Make(new DefinitionId("hero")));
        world.Step();
        List<EntityId> held = [];
        world.View.FindHeld(hero, held);
        EntityId axe = held[1];
        DefinitionId wolf = new("wolf");
        AbilityDefinition slash = abilities.Find(new("slash"))!;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        List<string> lines = [];

        List<AbilityBlow> blows = [];
        abilities.FindBlows(world.View, hero, slash, blows);
        double? seconds = abilities.GetSecondsBetweenUses(world.View, hero, slash);
        foreach (AbilityBlow blow in blows)
        {
            if (blow is { Numbers: { } numbers, Times: { } times, Chance: { } chance } && seconds is { } pause)
            {
                lines.Add($"{numbers.GetMean():0.#} a blow, {numbers.GetMean() * times * chance * blow.PerUse / pause:0.#} a second");
            }
        }

        // 6 in the mean, and half of the blows do twice as much.
        Assert.AreSequenceEqual(["9 a blow, 6 a second"], lines);

        List<ItemMove> moves = [];
        if (equipment.Plan(world.View, hero, axe, moves) is null)
        {
            world.View.AsIf(new AsIf { Moves = moves }, view =>
            {
                abilities.FindBlows(view, hero, slash, blows);
                return blows.Count;
            });
        }

        Assert.AreEqual(12, Assert.ContainsSingle(blows).Numbers!.Value.GetMean());

        lines.Clear();
        int worn = world.View.AsIf(new AsIf { Moves = moves }, view => ItemSets.CountWorn(view, hero, wolf));
        lines.Add($"{worn} of {itemSets.GetPieces(wolf).Count} worn");

        Assert.AreSequenceEqual(["1 of 2 worn"], lines);
    }
}
