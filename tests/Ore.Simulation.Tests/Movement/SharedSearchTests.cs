// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Movement;

[TestClass]
public sealed class SharedSearchTests
{
    private const int Rooms = 6;
    private const float RoomSize = 8;
    private const ulong Door = 1;
    private const int DoorRow = 2;
    private const int NodesPerStep = 60;

    private static readonly NavigationAgentType Person = new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 };
    private static readonly NavigationMesh Mesh = MakeRooms();
    private static readonly RuleSchema Schema = MakeSchema();
    private static readonly Vector3 Goal = MiddleOf(Rooms - 1, Rooms - 1);

    [TestMethod]
    [DataRow(false, 0f)]
    [DataRow(true, 0f, DisplayName = "A door closes while they wait")]
    [DataRow(false, 1.5f, DisplayName = "Each has a place of their own at the goal")]
    public void CrowdWalksTheSameAfterALoadInEachStep(bool closesDoor, float apart)
    {
        List<Vector3[]> played = Play(24, closesDoor, apart);
        List<Vector3[]> loaded = Play(24, closesDoor, apart, isLoaded: true);

        AssertSame(played, loaded);
        Assert.IsTrue(played[^1].All(place => Vector3.Distance(place, Goal) < 3), string.Join("; ", played[^1]));
        if (closesDoor)
        {
            List<Vector3[]> open = Play(24, closesDoor: false, apart);
            Assert.IsFalse(open.Zip(played).All(static pair => pair.First.AsSpan().SequenceEqual(pair.Second)));
        }
    }

    [TestMethod]
    public void CrowdSetsOffSoonerAndNoStepLooksAtMuchMoreThanItsBudget()
    {
        List<long> looked = [];
        List<Vector3[]> shared = Play(24, looked: looked);
        List<Vector3[]> alone = Play(24, sharesSearches: false);

        Assert.IsLessThan(StepWhenAllWalk(alone) / 2, StepWhenAllWalk(shared));
        // The way that is taken last can be longer than what was left.
        Assert.IsLessThan(NodesPerStep * 1.5, looked.Max());
    }

    [TestMethod]
    public void PartyWalksAsWithoutSharing()
    {
        List<Vector3[]> shared = Play(4);
        List<Vector3[]> alone = Play(4, sharesSearches: false);

        AssertSame(alone, shared);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "With a load in each step")]
    public void CrowdSetsOffOneByOneBehindAGoalThatIsElsewhereInEachStep(bool isLoaded)
    {
        const int Steps = 30;
        List<long> looked = [];
        List<Vector3[]> places = Play(24, steps: Steps, isLoaded: isLoaded, goalAt: GoalAt, afterStep: (world, walks) => looked.Add(NodesOf(world, walks)));

        Assert.IsLessThanOrEqualTo(NodesPerStep, looked.Max());
        Assert.IsGreaterThanOrEqualTo(Steps * 2 / 3, places[^1].Zip(places[0]).Count(static pair => pair.First != pair.Second));

        static Vector3 GoalAt(int step) => MiddleOf(Rooms - 1, step % Rooms);
    }

    [TestMethod]
    public void CrowdWalksTheSameAfterALoadInEachStepBehindAGoalThatWalks()
    {
        List<Vector3[]> played = Play(24, isLoaded: false, goalAt: GoalAt);
        List<Vector3[]> loaded = Play(24, isLoaded: true, goalAt: GoalAt);

        AssertSame(played, loaded);
        // A walk ends where it catches the goal, somewhere in the last row.
        Assert.IsTrue(played[^1].All(static place => Math.Abs(place.Z - Goal.Z) < 3));

        // At 5 m/s along the last row, and back from halfway.
        static Vector3 GoalAt(int step) => Goal - new Vector3(Math.Abs((step * 0.25f % 48) - 24), 0, 0);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void CrowdSetsOffAsSoonAsWithoutSharingWhileTheGroundKeepsChanging(int everySteps)
    {
        List<Vector3[]> shared = Play(24, steps: 60, costOfMud: Cost);
        List<Vector3[]> loaded = Play(24, steps: 60, isLoaded: true, costOfMud: Cost);
        List<Vector3[]> alone = Play(24, steps: 60, sharesSearches: false, costOfMud: Cost);

        AssertSame(shared, loaded);
        // The steps before the first change, in which the first search grows, are lost.
        Assert.IsLessThanOrEqualTo(StepWhenAllWalk(alone) + everySteps, StepWhenAllWalk(shared));
        Assert.IsPositive(StepWhenAllWalk(shared));

        float Cost(int step) => 1 + (step / everySteps % 2);
    }

    [TestMethod]
    public void SearchBeginsAnewWithinTheBudgetAfterAChangeOfATerrainCost()
    {
        List<long> played = Look(isLoaded: false);
        List<long> loaded = Look(isLoaded: true);

        Assert.IsGreaterThan(NodesPerStep, played[1]);
        Assert.IsLessThanOrEqualTo(NodesPerStep, played[2]);
        Assert.AreSequenceEqual(played, loaded);

        static List<long> Look(bool isLoaded)
        {
            List<long> looked = [];
            Play(24, steps: 6, isLoaded: isLoaded, costOfMud: static step => step < 2 ? 1 : 3, afterStep: (world, walks) => looked.Add(NodesOf(world, walks)));
            return looked;
        }
    }

    // How far the search has come that those who still wait remember.
    private static long NodesOf(World world, List<EntityId> walks) =>
        walks.Max(walk => world.View.TryGet(walk, Schema.Movement!.SharedSearch, out SharedSearchSeen seen) ? seen.Nodes : 0);

    private static void AssertSame(List<Vector3[]> played, List<Vector3[]> other)
    {
        for (int step = 0; step < played.Count; step++)
        {
            Assert.AreSequenceEqual(played[step], other[step], $"Step {step}.");
        }
    }

    private static int StepWhenAllWalk(List<Vector3[]> places) =>
        places.FindIndex(step => step.Zip(places[0]).All(static pair => pair.First != pair.Second));

    private static List<Vector3[]> Play(
        int people,
        bool closesDoor = false,
        float apart = 0,
        bool isLoaded = false,
        bool sharesSearches = true,
        int steps = 500,
        Func<int, float>? costOfMud = null,
        Func<int, Vector3>? goalAt = null,
        Action<World, List<EntityId>>? afterStep = null,
        List<long>? looked = null)
    {
        DotRecastNavigator navigator = new(Mesh) { SharesSearches = sharesSearches };
        World world = new(Schema, ticksPerSecond: 20, seed: 1, navigator: navigator) { ThrowsOnRuleError = true };
        List<EntityId> walkers = [];
        List<EntityId> walks = [];
        Random random = new(4);
        for (int index = 0; index < people; index++)
        {
            Vector3 aside = new(((index % 5) - 2) * apart / 2, 0, ((index / 5) - 2) * apart / 2);
            Vector3 start = MiddleOf(random.Next(3), random.Next(3)) + new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f);
            walkers.Add(world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new(start) }));
            NavigationPlace goal = new((goalAt?.Invoke(0) ?? Goal) + aside);
            walks.Add(world.Attach(walkers[^1], new Walk(goal, speed: 6) { IgnoresOthers = true }));
        }
        List<Vector3[]> places = [];
        for (int step = 0; step < steps; step++)
        {
            if (closesDoor && step == 3)
            {
                DotRecastNavigator ground = navigator;
                world.ChangeGround(() => ground.SetClosed(Door, closed: true));
            }
            if (costOfMud is not null)
            {
                DotRecastNavigator ground = navigator;
                world.ChangeGround(() => ground.SetTerrainCost("mud", costOfMud(step)));
            }
            for (int index = 0; goalAt is not null && step > 0 && index < people; index++)
            {
                world.Request(Schema.Movement!.Redirect, new WalkRedirect(walkers[index], walks[index], new(goalAt(step)), 0, 6));
            }
            long before = navigator.VisitedNodes;
            world.Step();
            looked?.Add(navigator.VisitedNodes - before);
            afterStep?.Invoke(world, walks);
            if (isLoaded)
            {
                navigator = new DotRecastNavigator(Mesh) { SharesSearches = sharesSearches };
                navigator.SetClosed(Door, closesDoor && step >= 3);
                navigator.SetTerrainCost("mud", costOfMud?.Invoke(step) ?? 1);
                world = Load(world, navigator);
            }
            places.Add([.. walkers.Select(walker => world.View.GetPlace(walker).Position)]);
        }
        return places;
    }

    private static World Load(World world, INavigator navigator)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        World loaded = World.Load(Schema, json.ToArray(), navigator: navigator);
        loaded.ThrowsOnRuleError = true;
        return loaded;
    }

    private static RuleSchema MakeSchema()
    {
        RuleSchemaBuilder rules = new();
        rules.AddMovement(new MovementOptions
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
            AgentTypes = [Person],
            PathNodesPerStep = NodesPerStep,
        });
        return rules.Build(new ContentReader());
    }

    private static Vector3 MiddleOf(int x, int z) => new((x * RoomSize) + 5, 0, (z * RoomSize) + 5);

    // Rooms of 6 m with walls of 2 m between them. Each has a door to the next one along X, and every second one along Z.
    private static NavigationMesh MakeRooms()
    {
        const int Cells = (Rooms * 4) + 1;
        List<Vector3> vertices = [];
        List<int> triangles = [];
        Dictionary<ulong, NavigationObstacle> doors = [];
        for (int x = 0; x < Cells; x++)
        {
            for (int z = 0; z < Cells; z++)
            {
                bool isDoorAlongX = x % 4 == 0 && x > 0 && x < Cells - 1 && z % 4 == 2;
                bool isDoorAlongZ = z % 4 == 0 && z > 0 && z < Cells - 1 && x % 8 == 2;
                if ((x % 4 != 0 && z % 4 != 0) || isDoorAlongX || isDoorAlongZ)
                {
                    int first = vertices.Count;
                    vertices.AddRange([new(x * 2, 0, z * 2), new(x * 2, 0, (z + 1) * 2), new((x + 1) * 2, 0, (z + 1) * 2), new((x + 1) * 2, 0, z * 2)]);
                    triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
                }
            }
        }
        // On the way of some of the crowd, and there are others.
        doors.Add(Door, new NavigationObstacle(new((3 * RoomSize) + 1, 1, (DoorRow * RoomSize) + 5), new(0.4f, 2, 2), 0));
        return NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = vertices,
                Triangles = triangles,
                TriangleLayers = [.. Enumerable.Repeat(1u, triangles.Count / 3)],
                PreparedObstacles = doors,
            },
            new NavigationMeshSettings());
    }
}
