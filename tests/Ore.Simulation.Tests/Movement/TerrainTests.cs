// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Movement;

[TestClass]
public sealed class TerrainTests
{
    private const string Swamp = """[{ "id": "swamp", "speed": 0.5 }]""";

    [TestMethod]
    public void SomebodyIsAsFastAsTheTerrainUnderThemAllowsAndRulesCount()
    {
        World world = new(Build(Swamp), ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(Ground("east", 8, "swamp"))) { ThrowsOnRuleError = true };
        EntityId walker = Create(world, 2);
        EntityId wader = Create(world, 6);
        world.Attach(wader, new WaderParameters());
        EntityId walk = world.Attach(walker, new Walk(new NavigationPlace(new(15, 0, 2)), speed: 2));
        world.Attach(wader, new Walk(new NavigationPlace(new(15, 0, 6)), speed: 2));

        for (int step = 0; step < 40; step++)
        {
            world.Step();
        }

        // 6 m of plain ground at 2 m/s, and then the swamp for a second.
        Assert.AreEqual(9, world.View.GetPlace(walker).Position.X, 0.3f);
        Assert.AreEqual(10, world.View.GetPlace(wader).Position.X, 0.3f);
        Assert.AreEqual(1, world.View.GetMoveSpeed(new MoveSpeed(walker, walk, 2)));
        Assert.IsTrue(world.View.TryGetWalk(walker, out CurrentWalk current));
        Assert.AreEqual(1, current.Speed);

        world.Attach(walker, new Hover());
        world.Step();
        Assert.AreEqual(2, world.View.GetMoveSpeed(new MoveSpeed(walker, walk, 2)));
    }

    [TestMethod]
    public void WhoeverGoesRoundDearGroundInTheShapeOfAUStaysOffItAndIsNotSlowed()
    {
        // The start lies within the U, which is open to the west, and the goal behind it.
        (float X0, float Z0, float X1, float Z1)[] dear = [(6, 4, 16, 6), (14, 6, 16, 14), (6, 14, 16, 16)];
        World world = new(
            Build("""[{ "id": "swamp", "speed": 0.5, "pathCost": 12 }]"""),
            ticksPerSecond: 10,
            seed: 1,
            navigator: new DotRecastNavigator(NavigationMesh.Build(Squares(24, 20, (x, z) => dear.Any(one => x >= one.X0 && x < one.X1 && z >= one.Z0 && z < one.Z1) ? "swamp" : null), new NavigationMeshSettings())))
        { ThrowsOnRuleError = true };
        EntityId walker = Create(world, 9, x: 10);
        world.Attach(walker, new Walk(new NavigationPlace(new(20, 0, 10)), speed: 3));

        // The way is 26 m long.
        for (int step = 0; step < 90; step++)
        {
            world.Step();
            Vector3 at = world.View.GetPlace(walker).Position;
            // The mesh is made of cells, so its border is not exactly that of the ground.
            Assert.IsFalse(
                dear.Any(one => at.X > one.X0 + 0.3f && at.X < one.X1 - 0.3f && at.Z > one.Z0 + 0.3f && at.Z < one.Z1 - 0.3f), $"in the swamp at {at}");
        }

        Assert.AreEqual(0, Vector3.Distance(new(20, 0, 10), world.View.GetPlace(walker).Position), 0.1f);
    }

    [TestMethod]
    public void AlongItsEdgeTheTerrainThatCostsLessCounts()
    {
        DotRecastNavigator navigator = new(NavigationMesh.Build(Squares(24, 20, static (x, _) => x == 8 ? "swamp" : null), new NavigationMeshSettings()));
        navigator.SetTerrainCost("swamp", 2);
        string?[] across = [.. new[] { 7.9f, 8.01f, 8.05f, 9, 9.95f, 9.99f, 10.1f }.Select(x => navigator.GetTerrain(new(new(x, 0, 7))))];

        CollectionAssert.AreEqual(new[] { null, null, "swamp", "swamp", "swamp", null, null }, across);
    }

    [TestMethod]
    public void TheWayAndTheGoalThatCostLeastAreChosen()
    {
        DotRecastNavigator navigator = new(NavigationMesh.Build(Squares(24, 20, static (x, z) => x == 8 && z < 16 ? "swamp" : null), new NavigationMeshSettings()));
        int walker = navigator.AddAgentType(new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 });
        NavigationPlace start = new(new(4, 0, 2));
        NavigationPlace across = new(new(14, 0, 2));
        NavigationPlace farther = new(new(4, 0, 16));
        List<NavigationPlace> corners = [];

        navigator.SetTerrainCost("swamp", 5);
        PathResult through = navigator.FindPath(new() { AgentType = walker, Start = start, Goals = [across] }, corners);
        PathResult chosen = navigator.FindPath(new() { AgentType = walker, Start = start, Goals = [across, farther], GoalChoice = GoalChoice.ShortestWalk }, corners);
        Assert.IsTrue(navigator.IsClear(walker, [start, across], out float straight));
        navigator.SetTerrainCost("swamp", 20);
        PathResult round = navigator.FindPath(new() { AgentType = walker, Start = start, Goals = [across] }, corners);

        Assert.AreEqual(10, through.Length, 0.1f);
        // 2 m of the 10 cost five times as much. The mesh is made of cells, so its border can be a little off.
        Assert.AreEqual(18, through.Cost, 2);
        Assert.AreEqual(through.Cost, straight, 0.1f);
        Assert.AreEqual(1, chosen.Goal);
        Assert.IsGreaterThan(25, round.Length);
        Assert.AreEqual(round.Length, round.Cost, 0.5f);
    }

    [TestMethod]
    public void GroundOfATerrainThatContentLacksIsRefusedWhenItComes()
    {
        DotRecastNavigator navigator = new(new NavigationMeshSettings());
        World world = new(Build(Swamp), ticksPerSecond: 10, seed: 1, navigator: navigator);

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => world.ChangeGround(() => navigator.Add(Ground("east", 8, "swanp"))));

        Assert.Contains("'swanp'", error.Message);
    }

    [TestMethod]
    public void ATerrainThatStopsEverybodyIsAProblemOfTheContent()
    {
        IReadOnlyList<ContentProblem> problems = Problems("""[{ "id": "swamp", "speed": 0 }]""");

        Assert.Contains("The factor 0 is not above 0.", Assert.ContainsSingle(problems).ToString());
    }

    private static EntityId Create(World world, float z, float x = 2)
    {
        EntityId who = world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new(new(x, 0, z)) });
        world.Land();
        return who;
    }

    // Squares of 2 m, each with a terrain of its own.
    private static NavigationGeometry Squares(int width, int depth, Func<int, int, string?> terrainAt)
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        List<string?> terrains = [];
        for (int x = 0; x < width; x += 2)
        {
            for (int z = 0; z < depth; z += 2)
            {
                int first = vertices.Count;
                vertices.AddRange([new(x, 0, z), new(x, 0, z + 2), new(x + 2, 0, z + 2), new(x + 2, 0, z)]);
                triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
                terrains.AddRange([terrainAt(x, z), terrainAt(x, z)]);
            }
        }
        return new() { Vertices = vertices, Triangles = triangles, TriangleLayers = [.. terrains.Select(static _ => 1u)], TriangleTerrains = terrains };
    }

    // A floor of 16 m by 8 m that has the terrain from a place along X on.
    private static NavigationMesh Ground(string region, float from, string terrain) => NavigationMesh.BuildRegions(
        new Dictionary<string, NavigationGeometry>
        {
            [region] = new()
            {
                Vertices = [new(0, 0, 0), new(0, 0, 8), new(from, 0, 8), new(from, 0, 0), new(16, 0, 8), new(16, 0, 0)],
                Triangles = [0, 1, 2, 0, 2, 3, 3, 2, 4, 3, 4, 5],
                TriangleLayers = [1, 1, 1, 1],
                TriangleTerrains = [null, null, terrain, terrain],
            },
        },
        new NavigationMeshSettings())[0];

    private static RuleSchema Build(string terrains)
    {
        Assert.IsTrue(Prepare(terrains).TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        return schema!;
    }

    private static IReadOnlyList<ContentProblem> Problems(string terrains)
    {
        Assert.IsFalse(Prepare(terrains).TryBuild(out _, out IReadOnlyList<ContentProblem> problems));
        return problems;
    }

    private static GameSetup Prepare(string terrains)
    {
        GameSetup setup = new(new MemoryContentFiles { ["terrains/all.json"] = terrains });
        setup.Rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 3,
                BlockedSeconds = 6,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.6f,
                NearGoalSeconds = 1.5f,
            },
            AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
            Terrains = setup.AddTerrains(),
        });
        setup.Rules.AddRule("wader", 1, new Wader());
        return setup;
    }

    private sealed record WaderParameters : RuleParameters;

    private sealed class Wader : Rule<WaderParameters>, IContribute<TerrainSpeed>
    {
        public void Contribute(RuleAnswer rule, in TerrainSpeed question, Role role, Contributions contributions) => contributions.Multiply(2);
    }
}
