// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Ore.Navigation.DotRecast.Tests;

[TestClass]
public sealed class SharedPathSearchTests
{
    private const ulong Door = 1;
    private const string Mud = "mud";
    private const int Cells = 24;

    private static readonly NavigationAgentType Walker = new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 };
    private static readonly Vector3 Island = new(61, 0, 1);
    private static readonly NavigationMesh Mesh = MakeGround();
    private static readonly NavigationPlace Goal = new(new(45, 0, 45));

    [TestMethod]
    [DataRow(false, 1f)]
    [DataRow(true, 1f, DisplayName = "With a closed door")]
    [DataRow(false, 4f, DisplayName = "With dear ground")]
    public void WaysAreClearAndAboutAsCheapAsAlone(bool isDoorClosed, float costOfMud)
    {
        DotRecastNavigator navigator = Make(isDoorClosed, costOfMud, out int walker);
        using ISharedPathSearch search = navigator.BeginSharedSearch(walker, navigator.FindSharedGoal(walker, Goal, 0))!;
        List<float> ratios = [];
        List<NavigationPlace> corners = [];
        foreach (NavigationPlace start in FindStarts(navigator, walker))
        {
            PathResult alone = Find(navigator, walker, start, null, corners);
            Assert.IsTrue(search.Reach(start, long.MaxValue));

            PathResult shared = Find(navigator, walker, start, search, corners);

            Assert.AreEqual(alone.Status, shared.Status);
            Assert.IsTrue(navigator.IsClear(walker, CollectionsMarshal.AsSpan(corners)), $"From {start}.");
            Assert.AreEqual((start.Position.X, start.Position.Z), (corners[0].Position.X, corners[0].Position.Z));
            ratios.Add(shared.Cost / alone.Cost);
        }
        // Both measure from the middle of one edge to the next, one from the start and the other from the goal.
        Assert.IsLessThan(1.05f, ratios.Average());
        Assert.IsLessThan(1.25f, ratios.Max());
    }

    [TestMethod]
    public void WaysDependNeitherOnTheOrderNorOnWhereTheSearchStopped()
    {
        DotRecastNavigator navigator = Make(isDoorClosed: false, costOfMud: 1, out int walker);
        List<NavigationPlace> starts = FindStarts(navigator, walker);
        long goal = navigator.FindSharedGoal(walker, Goal, 0);

        Dictionary<NavigationPlace, string> atOnce = FindAll(navigator, walker, goal, starts, most: long.MaxValue);
        starts.Reverse();
        Dictionary<NavigationPlace, string> inParts = FindAll(navigator, walker, goal, starts, most: 3);

        foreach (NavigationPlace start in starts)
        {
            Assert.AreEqual(atOnce[start], inParts[start], $"From {start}.");
        }
    }

    [TestMethod]
    public void SearchThatGoesOnAfterALoadKnowsTheSame()
    {
        DotRecastNavigator navigator = Make(isDoorClosed: false, costOfMud: 1, out int walker);
        NavigationPlace start = new(new(3, 0, 3));
        long goal = navigator.FindSharedGoal(walker, Goal, 0);
        using ISharedPathSearch before = navigator.BeginSharedSearch(walker, goal)!;
        Assert.IsFalse(before.Reach(start, 20));
        Assert.AreEqual(20, before.Nodes);
        using ISharedPathSearch after = navigator.BeginSharedSearch(walker, goal)!;
        long visited = navigator.VisitedNodes;

        after.GoOnTo(before.Nodes);

        Assert.AreEqual((20, visited), (after.Nodes, navigator.VisitedNodes));
        Assert.IsTrue(before.Reach(start, long.MaxValue));
        Assert.IsTrue(after.Reach(start, long.MaxValue));
        Assert.AreEqual(before.Nodes, after.Nodes);
    }

    [TestMethod]
    public void SearchIsNoLongerUsedOnceTheGroundHasChanged()
    {
        DotRecastNavigator navigator = Make(isDoorClosed: false, costOfMud: 1, out int walker);
        NavigationPlace start = new(new(3, 0, 3));
        using ISharedPathSearch search = navigator.BeginSharedSearch(walker, navigator.FindSharedGoal(walker, Goal, 0))!;
        Assert.IsTrue(search.Reach(start, long.MaxValue));
        Assert.IsTrue(search.IsCurrent);

        navigator.SetClosed(Door, closed: true);

        List<NavigationPlace> corners = [];
        Assert.IsFalse(search.IsCurrent);
        Find(navigator, walker, start, search, corners);
        Assert.IsTrue(navigator.IsClear(walker, CollectionsMarshal.AsSpan(corners)));
    }

    [TestMethod]
    public void NoSearchIsSharedWhereTheGameLeavesItOutOrTheGoalHasNoGround()
    {
        DotRecastNavigator without = new(Mesh) { SharesSearches = false };
        DotRecastNavigator navigator = Make(isDoorClosed: false, costOfMud: 1, out int walker);

        Assert.AreEqual(0, without.FindSharedGoal(without.AddAgentType(Walker), Goal, 0));
        Assert.AreEqual(0, navigator.FindSharedGoal(walker, new(new(500, 0, 500)), 0));
    }

    [TestMethod]
    public void SearchIsNotMadeForOneWhoCannotReachTheGoal()
    {
        DotRecastNavigator navigator = Make(isDoorClosed: false, costOfMud: 1, out int walker);
        using ISharedPathSearch search = navigator.BeginSharedSearch(walker, navigator.FindSharedGoal(walker, Goal, 0))!;

        Assert.IsTrue(search.Reach(new(Island), long.MaxValue));
        Assert.IsTrue(search.Reach(new(new(500, 0, 500)), long.MaxValue));

        Assert.AreEqual(0, search.Nodes);
        Assert.AreEqual(PathStatus.NoWay, Find(navigator, walker, new(Island), search, []).Status);
    }

    [TestMethod]
    public void SearchThatUsesTheMemoryOfAnotherAllocatesNothing()
    {
        DotRecastNavigator navigator = Make(isDoorClosed: false, costOfMud: 1, out int walker);
        List<NavigationPlace> corners = [];
        NavigationPlace start = new(new(3, 0, 3));

        void Search()
        {
            using ISharedPathSearch search = navigator.BeginSharedSearch(walker, navigator.FindSharedGoal(walker, Goal, 0))!;
            search.Reach(start, long.MaxValue);
            Find(navigator, walker, start, search, corners);
        }

        for (int warm = 0; warm < 100; warm++)
        {
            Search();
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        Search();

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    private static Dictionary<NavigationPlace, string> FindAll(DotRecastNavigator navigator, int walker, long goal, List<NavigationPlace> starts, long most)
    {
        using ISharedPathSearch search = navigator.BeginSharedSearch(walker, goal)!;
        Dictionary<NavigationPlace, string> found = [];
        List<NavigationPlace> corners = [];
        foreach (NavigationPlace start in starts)
        {
            while (!search.Reach(start, most))
            {
            }
            Find(navigator, walker, start, search, corners);
            found.Add(start, string.Join(' ', corners));
        }
        return found;
    }

    private static PathResult Find(
        DotRecastNavigator navigator, int walker, NavigationPlace start, ISharedPathSearch? search, List<NavigationPlace> corners) =>
        navigator.FindPath(new PathRequest { AgentType = walker, Start = start, Goals = [Goal], SharedSearch = search }, corners);

    private static List<NavigationPlace> FindStarts(DotRecastNavigator navigator, int walker)
    {
        List<NavigationPlace> starts = [];
        for (int x = 1; x < Cells * 2; x += 4)
        {
            for (int z = 1; z < Cells * 2; z += 4)
            {
                NavigationPlace place = new(new(x + 0.3f, 0, z + 0.6f));
                if (navigator.CanStand(walker, place, 0))
                {
                    starts.Add(place);
                }
            }
        }
        Assert.IsGreaterThan(50, starts.Count);
        return starts;
    }

    private static DotRecastNavigator Make(bool isDoorClosed, float costOfMud, out int walker)
    {
        DotRecastNavigator navigator = new(Mesh);
        walker = navigator.AddAgentType(Walker);
        navigator.SetTerrainCost(Mud, costOfMud);
        navigator.SetClosed(Door, isDoorClosed);
        return navigator;
    }

    // Open ground with pillars and a wall across, which has a door in the middle and a gap at each end. Mud lies on one side of it. Beside it is an island.
    private static NavigationMesh MakeGround()
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        List<string?> terrains = [];
        for (int x = 0; x < Cells + 8; x++)
        {
            for (int z = 0; z < Cells; z++)
            {
                bool isWall = x == Cells / 2 && z is not (0 or 1 or (Cells / 2) or (Cells / 2) + 1 or Cells - 1 or Cells - 2);
                bool isWater = x >= Cells && (x < Cells + 4 || z > 4);
                if (isWall || isWater || (x % 5 == 3 && z % 4 == 2))
                {
                    continue;
                }
                int first = vertices.Count;
                vertices.AddRange([new(x * 2, 0, z * 2), new(x * 2, 0, (z + 1) * 2), new((x + 1) * 2, 0, (z + 1) * 2), new((x + 1) * 2, 0, z * 2)]);
                triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
                string? terrain = x is > 14 and < 20 && z is > 5 and < 18 ? Mud : null;
                terrains.AddRange([terrain, terrain]);
            }
        }
        return NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = vertices,
                Triangles = triangles,
                TriangleLayers = [.. Enumerable.Repeat(1u, triangles.Count / 3)],
                TriangleTerrains = terrains,
                PreparedObstacles = new Dictionary<ulong, NavigationObstacle> { [Door] = new(new(Cells + 1, 1, Cells + 2), new(0.4f, 2, 4), 0) },
            },
            new NavigationMeshSettings());
    }
}
