// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Tests.Triggers;

/// <summary>A lever whose trigger sends two lifts past each other, made of content alone.</summary>
[TestClass]
public sealed class LiftTests
{
    private const int TicksPerSecond = 20;

    private const string Things = """
        [{ "id": "lift", "what": "deck", "at": [1.75, 0, 0], "rules": {
             "platform": { "rule": "things:platform", "stops": { "up": { "at": [1.75, 6, 4] } } } } },
         { "id": "counterweight", "what": "deck", "at": [1.75, 6, -10], "rules": {
             "mechanism": { "startsAt": "up" },
             "platform": { "rule": "things:platform", "stops": { "down": { "at": [1.75, 0, -14] } } } } },
         { "id": "lever", "at": [-1, 0.5, 4], "volume": { "shape": { "kind": "box", "size": [0.3, 1, 0.3], "facing": 0 } },
           "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["off", "on"], "seconds": 1 },
             "usable": { "rule": "things:usable", "boards": { "platform": "lift", "in": "down" } } } }]
        """;

    private const string Sends = """
        [{ "id": "lever_is_used", "on": [{ "signal": "lever" }], "when": "goes_to(lever, on)", "do": [
            { "command": "move", "thing": "lift", "position": "up" }, { "command": "move", "thing": "counterweight", "position": "down" }] }]
        """;

    [TestMethod]
    public void ATriggerSendsTheLiftWithTheWholePartyAndTheOtherOnePastIt()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """
                [{ "id": "deck", "volume": { "shape": { "kind": "box", "size": [3.5, 2.3, 3.5], "facing": 0 }, "offset": [0, 1.05, 0] },
                   "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"], "seconds": 2 } } }]
                """,
            ["levels/shaft.json"] = Things,
            ["triggers/all.json"] = Sends,
        });
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        rules.AddGroups(new GroupOptions());
        BodyMovement movement = rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 4,
                BlockedSeconds = 10,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        setup.AddUsables(new UsableOptions { Mechanisms = setup.AddMechanisms(), Movement = movement, Orders = orders });
        Levels levels = setup.AddLevels(setup.AddEntities());
        LevelTriggers triggers = setup.AddTriggers(new TriggerOptions { Levels = levels });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        NavigationMesh ground = NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = [new(-12, 0, -20), new(-12, 0, 20), new(0, 0, 20), new(0, 0, -20), new(3.5f, 6, -20), new(3.5f, 6, 20), new(15, 6, 20), new(15, 6, -20)],
                Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7],
                TriangleLayers = [1, 1, 1, 1],
                Stops = levels.FindStops("shaft"),
            },
            new NavigationMeshSettings());
        Assert.IsEmpty(ground.UnjoinedStops);
        World world = new(schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(ground)) { ThrowsOnRuleError = true };
        triggers.Begin(world);
        levels.Create(world, "shaft");
        EntityId group = world.Create(new NewEntity { IsGroup = true });
        EntityId[] party = [.. new Vector3[] { new(-2, 0, 4), new(-4, 0, 1), new(-9, 0, -9) }.Select(at =>
            world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(at), Rules = [new Member(group)] }))];
        world.Step();
        Assert.IsTrue(world.View.TryFind(new("lever"), out EntityId lever) & world.View.TryFind(new("counterweight"), out EntityId other));

        world.Attach(party[0], new Use(lever, Position: "on", Speed: 3));
        for (int step = 0; step < 20 * TicksPerSecond && world.View.GetVolume(other).Position.Y > 1.1f; step++)
        {
            world.Step();
        }

        Assert.AreEqual(1.05f, world.View.GetVolume(other).Position.Y, 0.01f);
        Assert.IsTrue(party.All(who => Math.Abs(world.View.GetPlace(who).Position.Y - 6) < 0.1f));
    }
}
