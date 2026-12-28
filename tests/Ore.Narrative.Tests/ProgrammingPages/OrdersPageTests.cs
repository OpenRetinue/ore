// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Narrative.Tests.ProgrammingPages;

public sealed record Resting(float Seconds) : RuleParameters;

public sealed class RestingRule(StackId line) : Rule<Resting>
{
    private readonly StackId _line = line;

    protected override float GetDuration(Resting parameters) => parameters.Seconds;

    protected override StackId? GetStack(Resting parameters) => _line;

    protected override Lifetime? GetLifetime(Resting parameters) => Lifetime.UntilDown;
}

public readonly record struct RestOrder(float Seconds)
{
    public bool IsAdded { get; init; }
}

public sealed class RestOrders() : RuleOrderKind<RestOrder>(new DefinitionId("my_game:rest"))
{
    protected override Refusal? TryMake(WorldView world, EntityId who, in RestOrder order, out Attach attach)
    {
        attach = new Attach(who, new Resting(order.Seconds)) { Placing = order.IsAdded ? Placing.AsStep : Placing.Replace };
        return null;
    }

    protected override OrderNote Describe(WorldView world, in RestOrder order) => new(Number: order.Seconds);
}

/// <summary>The orders of docs/programming/orders.md.</summary>
[TestClass]
public sealed class OrdersPageTests
{
    private static readonly DefinitionId Pointer = new("pointer");

    private readonly World _world;
    private readonly ActorOrders _actorOrders;
    private readonly EntityId _hero;

    public OrdersPageTests()
    {
        GameSetup setup = new(new MemoryContentFiles { ["entities/all.json"] = """[{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 } }]""" });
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
        StackId line = new("orders") { IsLine = true };
        ActorOrders actorOrders = setup.Rules.AddOrders(new OrderOptions { Line = line });
        setup.Rules.AddRule("my_game:resting", 1, new RestingRule(line));
        EntityDefinitions entities = setup.AddEntities();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        NavigationMesh mesh = NavigationMesh.Build(
            new NavigationGeometry { Vertices = [new(-10, 0, -10), new(-10, 0, 10), new(10, 0, 10), new(10, 0, -10)], Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] },
            new NavigationMeshSettings());
        _actorOrders = actorOrders;
        _world = new World(schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(mesh)) { ThrowsOnRuleError = true };
        _hero = _world.Create(entities.Make(new DefinitionId("hero"), new NavigationPlace(default)) with { Name = new("hero") });
        _world.Step();
    }

    [TestMethod]
    public void TheHeroWalksAndRestsAfterThatUnlessAWindowIsOpen()
    {
        (World world, ActorOrders actorOrders, EntityId hero) = (_world, _actorOrders, _hero);
        Vector3 point = new(3, 0, 0);
        bool isWindowOpen = false;
        List<string> told = [];
        void Tell(Refusal why) => told.Add(why.Kind.ToString());

        Refusal noOrdersNow = new("a window is open") { Kind = new("my_game:window-open") };
        using PlayerOrders orders = new(new PlayerOrdersOptions { CheckAny = (_, _) => isWindowOpen ? noOrdersNow : null });
        orders.Begin(world);

        OrderReply reply = orders.Give(actorOrders.Walk, hero, new WalkOrder(new NavigationPlace(point), Speed: 5), new OrderGiving(By: Pointer, Press: OrderPress.Pressed));
        if (reply.Refusal is { } why && !reply.IsRepeated)
        {
            Tell(why);
        }

        RestOrders rest = new();
        orders.Give(rest, hero, new RestOrder(Seconds: 2) { IsAdded = true });

        for (int step = 0; step < 40; step++)
        {
            world.Step();
            world.Events.Deliver();
        }
        isWindowOpen = true;
        Tell(orders.Give(rest, hero, new RestOrder(Seconds: 2)).Refusal!);

        List<OrderEntry> lines = [];
        orders.CopyTo(lines);
        Assert.AreSequenceEqual([EndReason.Finished, EndReason.Finished, null], lines.Where(line => line.Who != default).Select(line => line.End));
        Assert.IsInRange(19, 21, lines[^2].EndStep - lines[^3].EndStep);
        Assert.AreSequenceEqual(["my_game:window-open"], told);
    }
}
