// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using DemoGame;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Orders;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;

namespace Ore.AI.Tests;

/// <summary>Plays the game of examples/DemoGame without a window, as it is and with what docs/content/getting-started.md adds.</summary>
[TestClass]
public sealed class DemoGameTests
{
    /// <summary>The heading of the tutorial, whose files need the rest of the game.</summary>
    internal const string Tutorial = "A first level";

    private static readonly string[] Folders = ["abilities", "attributes", "entities", "levels", "statuses", "triggers"];

    [TestMethod]
    public void TheHeroAndTheCompanionBeatTheWolfAndTheSpringHeals()
    {
        (GameRules rules, World world) = Start([]);
        (EntityId hero, EntityId companion, EntityId wolf) = (Find(world, "hero"), Find(world, "companion"), Find(world, "wolf_1"));

        Order(world, hero, rules.Abilities.UseOrder, new AbilityOrder(rules.Abilities.Find(new("slash")), new AbilityTarget(wolf)));
        bool bled = false;
        Run(world, seconds: 15, () => bled |= GameStatuses.Has(world.View, wolf, new("bleeding")));
        Assert.IsTrue(bled);
        Assert.IsTrue(world.View.IsDead(wolf));
        Assert.IsLessThan(3.5f, Vector3.Distance(world.View.GetPlace(hero).Position, world.View.GetPlace(companion).Position));

        double hurt = world.View.Get(hero, rules.Life);
        Order(world, hero, rules.Orders.Walk, new WalkOrder(new NavigationPlace(new Vector3(-6, 0, 6)), GameRules.WalkSpeed));
        Run(world, seconds: 10);
        Assert.IsGreaterThan(hurt, world.View.Get(hero, rules.Life));
    }

    [TestMethod]
    public void TheTutorialAddsAnOldWolfAChestAndSpikes()
    {
        (GameRules rules, World world) = Start(HowToPageTests.Answers[Tutorial]);
        EntityId hero = Find(world, "hero");
        Assert.AreEqual(50, world.View.GetMaximum(Find(world, "old_wolf_1"), rules.Life));

        Order(world, hero, rules.Usables.UseOrder, new UseThingOrder(Find(world, "chest_1"), GameRules.WalkSpeed));
        Run(world, seconds: 6);
        List<EntityId> coins = [];
        world.View.FindItemsNear(new Vector3(0, 0, 4), 3, coins);
        Assert.AreEqual(3, coins.Sum(world.View.GetCount));

        Order(world, hero, rules.Orders.Walk, new WalkOrder(new NavigationPlace(new Vector3(0, 0, -4)), GameRules.WalkSpeed));
        Run(world, seconds: 4);
        Assert.IsLessThan(100, world.View.Get(hero, rules.Life));
    }

    private static (GameRules Rules, World World) Start(IEnumerable<(string Path, string Json)> added)
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Ore.slnx")))
        {
            root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("Ore.slnx was not found above the tests.");
        }
        FolderContentFiles game = new(Path.Combine(root, "examples", "DemoGame"));
        MemoryContentFiles files = new();
        foreach (string path in Folders.SelectMany(game.List))
        {
            files[path] = game.ReadText(path);
        }
        foreach ((string path, string json) in added)
        {
            Assert.AreEqual(files.Exists(path) ? files.ReadText(path) : json, json, $"The tutorial shows another {path}.");
            files[path] = json;
        }
        GameRules rules = new(files);
        World? world = rules.Start("camp", ticksPerSecond: 60, out IReadOnlyList<ContentProblem> problems);
        Assert.IsNotNull(world, string.Join('\n', problems));
        world.ThrowsOnRuleError = true;
        world.Step();
        return (rules, world);
    }

    private static EntityId Find(World world, string name) =>
        world.View.TryFind(new DefinitionId(name), out EntityId found) ? found : throw new ArgumentException($"There is no '{name}'.", nameof(name));

    private static void Order<TOrder>(World world, EntityId who, OrderKind<TOrder> kind, TOrder order)
        where TOrder : struct
    {
        using PlayerOrders orders = new();
        orders.Begin(world);
        Assert.IsNull(orders.Give(kind, who, order).Refusal);
    }

    private static void Run(World world, int seconds, Action? eachStep = null)
    {
        for (int step = 0; step < seconds * world.TicksPerSecond; step++)
        {
            world.Step();
            world.Events.Deliver();
            eachStep?.Invoke();
        }
    }
}
