// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Navigation.Contract;

namespace Ore.Navigation.DotRecast.Tests;

[TestClass]
public sealed class DotRecastNavigatorTests : NavigatorContractTests
{
    private static readonly NavigationAgentType Walker =
        new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 };

    private static readonly NavigationMesh Mesh =
        NavigationMesh.Build(GeometryOf(new NavigationTestLevel()), new NavigationMeshSettings());

    [TestMethod]
    public void MeshFromAFileAnswersTheSame()
    {
        using MemoryStream file = new();
        Mesh.Save(file);
        file.Position = 0;
        DotRecastNavigator built = new(Mesh);
        DotRecastNavigator loaded = new(NavigationMesh.Load(file));
        built.AddAgentType(Walker);
        loaded.AddAgentType(Walker);

        Assert.AreEqual(file.Length, file.Position);
        Assert.AreSequenceEqual(PathAround(built), PathAround(loaded));
        Assert.IsGreaterThan(3, PathAround(loaded).Count);
    }

    [TestMethod]
    public void GroundInsideAnotherRegionIsLoadedOnlyWithItsOwn()
    {
        static NavigationGeometry Squares(params (float X, float Z)[] corners) => new()
        {
            Vertices = [.. corners.SelectMany(static c => new Vector3[] { new(c.X, 0, c.Z), new(c.X, 0, c.Z + 16), new(c.X + 16, 0, c.Z + 16), new(c.X + 16, 0, c.Z) })],
            Triangles = [.. Enumerable.Range(0, corners.Length).SelectMany(static i => new[] { i * 4, (i * 4) + 1, (i * 4) + 2, i * 4, (i * 4) + 2, (i * 4) + 3 })],
            TriangleLayers = [.. Enumerable.Repeat(1u, corners.Length * 2)],
        };
        Dictionary<string, NavigationMesh> regions = NavigationMesh.BuildRegions(
            new Dictionary<string, NavigationGeometry> { ["castle"] = Squares((0, 0), (16, 0), (0, 16)), ["court"] = Squares((16, 16)) },
            new NavigationMeshSettings()).ToDictionary(static mesh => mesh.Region);
        DotRecastNavigator navigator = new(regions["castle"]);

        Assert.AreEqual((true, false), (navigator.IsLoaded(new(8, 0, 24)), navigator.IsLoaded(new(24, 0, 24))));
    }

    [TestMethod]
    public void DamagedFileIsRefused()
    {
        using MemoryStream file = new();
        Mesh.Save(file);
        byte[] bytes = file.ToArray();

        Assert.ThrowsExactly<InvalidDataException>(() => NavigationMesh.Load(new MemoryStream(new byte[100])));
        Assert.ThrowsExactly<EndOfStreamException>(
            () => NavigationMesh.Load(new MemoryStream(bytes[..(bytes.Length / 2)])));
    }

    [TestMethod]
    public void PathSeesTheRegionsThatAreThereAndTheirGroundJoins()
    {
        using MemoryStream file = new();
        NavigationMesh.SaveRegions(file, BuildRegions(Floor(0, 16), Floor(16, 32)));
        file.Position = 0;
        Assert.AreSequenceEqual(["east", "west"], NavigationMesh.ListRegions(file));
        DotRecastNavigator navigator = new(new NavigationMeshSettings());
        int walker = navigator.AddAgentType(Walker);
        navigator.Add(Load(file, "west"));
        Assert.AreEqual(PathStatus.NearestReachable, FindAcross(navigator, walker).Status);
        long additions = navigator.Additions;

        navigator.Add(Load(file, "east"));
        Assert.AreEqual((PathStatus.Found, true), (FindAcross(navigator, walker).Status, navigator.Additions != additions));
        long revision = navigator.Revision;
        Assert.IsTrue(navigator.Remove("east"));

        Assert.AreEqual(PathStatus.NearestReachable, FindAcross(navigator, walker).Status);
        Assert.AreSequenceEqual(["west"], navigator.Pieces);
        Assert.AreNotEqual(revision, navigator.Revision);
    }

    [TestMethod]
    public void ANavigatorOfALevelHasRoomForThatAlone()
    {
        DotRecastNavigator navigator = new(NavigationMesh.Build(Floor(0, 16), new NavigationMeshSettings()));
        navigator.Remove("");

        string told = Assert.ThrowsExactly<InvalidOperationException>(
            () => navigator.Add(NavigationMesh.Build(Floor(0, 64), new NavigationMeshSettings()))).Message;

        Assert.Contains("has 8 tiles", told);
        Assert.Contains("more than the 2 ", told);
        DotRecastNavigator tooNarrow = new(NavigationMesh.Build(Floor(0, 0.5f), new NavigationMeshSettings()));
        Assert.IsFalse(tooNarrow.TryLocate(tooNarrow.AddAgentType(Walker), new(new(0.25f, 0, 4)), out _));
    }

    [TestMethod]
    public void ASearchOverMuchGroundLeavesNothingForTheNextFromClosedGround()
    {
        IReadOnlyList<NavigationMesh> regions = BuildRegions(Floor(0, 16), FloorWithHoles(16, cells: 40));
        NavigationMesh west = regions.Single(mesh => mesh.Region == "west");
        PathResult FindFromClosedGround(DotRecastNavigator navigator)
        {
            navigator.SetObstacle(1, new NavigationObstacle(new(2, 0.5f, 4), new(1, 1, 1), 0));
            return FindAcross(navigator, 0);
        }
        DotRecastNavigator fresh = new(west);
        fresh.AddAgentType(Walker);
        DotRecastNavigator navigator = new(west);
        int walker = navigator.AddAgentType(Walker);
        navigator.Add(regions.Single(mesh => mesh.Region == "east"));
        navigator.FindPath(new PathRequest { AgentType = walker, Start = new(new(2, 0, 4)), Goals = [new(new(300, 0, 4))], AllowNearestReachable = true }, []);

        navigator.Remove("east");

        Assert.AreEqual(FindFromClosedGround(fresh), FindFromClosedGround(navigator));
    }

    [TestMethod]
    public void BoxOnGroundThatComesLaterCountsOnIt()
    {
        IReadOnlyList<NavigationMesh> regions = BuildRegions(Floor(0, 16), Floor(16, 32));
        DotRecastNavigator navigator = new(regions.Single(mesh => mesh.Region == "west"));
        int walker = navigator.AddAgentType(Walker);
        navigator.SetObstacle(1, new NavigationObstacle(new(24, 0.5f, 4), new(2, 1, 20), 0));

        navigator.Add(regions.Single(mesh => mesh.Region == "east"));

        Assert.AreEqual(PathStatus.NearestReachable, FindAcross(navigator, walker).Status);
    }

    [TestMethod]
    public void WalkerLargerThanTheMeshAllowsIsRefused()
    {
        DotRecastNavigator navigator = new(Mesh);

        Assert.ThrowsExactly<ArgumentException>(() => navigator.AddAgentType(Walker with { Radius = 0.5f }));
        Assert.ThrowsExactly<ArgumentException>(() => navigator.AddAgentType(Walker with { Height = 2 }));
    }

    [TestMethod]
    public void BuildingCanBeCancelled()
    {
        Assert.ThrowsExactly<OperationCanceledException>(() => NavigationMesh.Build(
            GeometryOf(new NavigationTestLevel()), new NavigationMeshSettings(), new CancellationToken(true)));
    }

    [TestMethod]
    public void NarrowDoorAndSteepStairsAreWalkedWithTheDefaultSettings()
    {
        const int Steps = 8;
        const float Depth = 0.3f;
        const float Rise = 0.4f;
        const float HalfDoor = 0.6f;
        var turn = Matrix4x4.CreateRotationY(MathF.PI / 9);
        List<Vector3> vertices = [];
        List<uint> layers = [];
        AddQuad(1, new(-2, 0, -6), new(-2, 0, 0), new(2, 0, 0), new(2, 0, -6));
        foreach (float side in new[] { -2, HalfDoor })
        {
            float end = side + 2 - HalfDoor;
            AddQuad(0, new(side, 0, -3), new(side, 3, -3), new(end, 3, -3), new(end, 0, -3));
        }
        for (int i = 0; i < Steps; i++)
        {
            float z = i * Depth;
            float y = (i + 1) * Rise;
            float far = i < Steps - 1 ? z + Depth : z + 4;
            AddQuad(0, new(-2, y - Rise, z), new(-2, y, z), new(2, y, z), new(2, y - Rise, z));
            AddQuad(1, new(-2, y, z), new(-2, y, far), new(2, y, far), new(2, y, z));
        }
        NavigationGeometry geometry = new()
        {
            Vertices = vertices,
            Triangles = [.. Enumerable.Range(0, layers.Count / 2).Select(i => 4 * i).SelectMany(
                first => (int[])[first, first + 1, first + 2, first, first + 2, first + 3])],
            TriangleLayers = layers,
        };
        DotRecastNavigator navigator = new(NavigationMesh.Build(geometry, new NavigationMeshSettings()));
        navigator.AddAgentType(Walker);
        NavigationPlace start = new(Vector3.Transform(new(0, 0, -5), turn));
        NavigationPlace goal = new(Vector3.Transform(new(0, Steps * Rise, (Steps * Depth) + 2), turn));
        List<NavigationPlace> corners = [];

        PathResult result = navigator.FindPath(new() { AgentType = 0, Start = start, Goals = [goal] }, corners);

        Assert.AreEqual(PathStatus.Found, result.Status);
        AssertIsWalkedToTheEnd(navigator, corners);

        void AddQuad(uint layer, params ReadOnlySpan<Vector3> quad)
        {
            foreach (Vector3 corner in quad)
            {
                vertices.Add(Vector3.Transform(corner, turn));
            }
            layers.AddRange([layer, layer]);
        }
    }

    // Another machine can work out that an obstacle beside the border of a tile is not on it. It is moved in the file instead, which has the same effect.
    [TestMethod]
    public void WhichObstaclesAreOnATileIsReadFromTheFile()
    {
        NavigationObstacle beside = new(new(8.5f, 1, 4), new(0.4f, 2, 9), 0);
        NavigationObstacle moved = beside with { Center = new(20.5f, 1, 4) };
        NavigationMesh mesh = NavigationMesh.Build(
            Floor(0, 32) with { PreparedObstacles = new Dictionary<ulong, NavigationObstacle> { [1] = beside, [2] = beside with { Center = new(4, 1, 4) } } },
            new NavigationMeshSettings());
        using MemoryStream file = new();
        mesh.Save(file);
        Span<byte> bytes = file.GetBuffer().AsSpan(0, (int)file.Length);
        int at = bytes.IndexOf(MemoryMarshal.AsBytes<NavigationObstacle>([beside]));
        MemoryMarshal.AsBytes<NavigationObstacle>([moved]).CopyTo(bytes[at..]);
        file.Position = 0;
        DotRecastNavigator navigator = new(NavigationMesh.Load(file));
        int walker = navigator.AddAgentType(Walker);
        (NavigationPlace west, NavigationPlace middle, NavigationPlace east) = (new(new(1, 0, 4)), new(new(6, 0, 4)), new(new(12, 0, 4)));

        navigator.SetClosed(2, true);
        Assert.IsFalse(navigator.CanReach(walker, west, middle, 0.1f));
        Assert.IsTrue(navigator.CanReach(walker, middle, east, 0.1f));
        navigator.SetClosed(2, false);
        navigator.SetClosed(1, true);
        Assert.IsTrue(navigator.CanReach(walker, west, middle, 0.1f));
        Assert.IsFalse(navigator.CanReach(walker, middle, east, 0.1f));
    }

    // Some of the crates lie on the border between two tiles.
    [TestMethod]
    public void ManyObstaclesOnOneTileCloseTheGroundWithoutBuildingItAgain()
    {
        NavigationTestLevel level = new();
        var crates = Enumerable.Range(0, 30).ToDictionary(
            i => (ulong)i,
            i => new NavigationObstacle(new(2 + (i % 6 * 2), 0.5f, 1 + (i / 6 * 2.5f)), new(0.5f, 1, 0.5f), 0));
        DotRecastNavigator navigator = new(NavigationMesh.Build(
            GeometryOf(level) with { PreparedObstacles = crates }, new NavigationMeshSettings { TileSize = 8 }));
        int walker = navigator.AddAgentType(Walker);

        foreach ((ulong key, NavigationObstacle crate) in crates)
        {
            NavigationPlace place = new(crate.Center with { Y = 0 });
            Assert.IsTrue(navigator.CanStand(walker, place, 0));
            Assert.IsTrue(navigator.SetObstacle(1000, crate));
            Assert.IsFalse(navigator.CanStand(walker, place, 0));
            navigator.RemoveObstacle(1000);
            Assert.IsTrue(navigator.CanStand(walker, place, 0));
        }
    }

    [TestMethod]
    public void BoxSetBeforeTheGroundThatPreparedItComesIsPreparedOnceItCame()
    {
        NavigationObstacle door = new(new(24, 0.5f, 4), new(0.5f, 1, 1), 0);
        IReadOnlyList<NavigationMesh> regions = BuildRegions(
            Floor(0, 16), Floor(16, 32) with { PreparedObstacles = new Dictionary<ulong, NavigationObstacle> { [1] = door } });
        DotRecastNavigator navigator = new(regions.Single(mesh => mesh.Region == "west"));
        Assert.IsFalse(navigator.SetObstacle(1, door));

        navigator.Add(regions.Single(mesh => mesh.Region == "east"));

        Assert.IsTrue(navigator.SetObstacle(1, door));
    }

    [TestMethod]
    public void LinesOfTheGroundSayWhereItEndsAndWhatIsClosed()
    {
        DotRecastNavigator navigator = new(Mesh);
        List<GroundLine> lines = [];

        navigator.FindLines(new(8, 0, 11), 2, lines);
        Assert.IsNotEmpty(lines, "two tiles meet there");
        Assert.IsTrue(lines.TrueForAll(static line => line.Kind == GroundLineKind.Within));

        navigator.FindLines(new(5, 0, 13), 2, lines);
        List<GroundLine> borders = lines.FindAll(static line => line.Kind == GroundLineKind.Border);
        Assert.IsNotEmpty(borders);
        Assert.IsTrue(borders.TrueForAll(static line => Math.Abs(line.Start.Z - 14.4f) < 0.35f && Math.Abs(line.End.Z - 14.4f) < 0.35f));

        Vector3 door = new(15, 0, 15);
        navigator.FindLines(door, 0.5f, lines);
        Assert.DoesNotContain(static line => line.Kind == GroundLineKind.Closed, lines);
        navigator.SetClosed(NavigationTestLevel.Door, closed: true);
        navigator.FindLines(door, 0.5f, lines);
        Assert.HasCount(lines.Count, lines.DistinctBy(static line => (line.Start + line.End, Vector3.Distance(line.Start, line.End))).ToList(), "none is there twice");
        navigator.FindLines(door, 1, lines);
        Assert.Contains(static line => line.Kind == GroundLineKind.Closed && line.Start.Z < 14.5f && line.End.Z < 14.5f, lines, "also towards open ground");
    }

    [TestMethod]
    public void BoxThatIsPreparedClosesUntilNothingClosesItAnyMore()
    {
        NavigationTestLevel level = new();
        NavigationObstacle crate = new(new(6, 0.5f, 6), new(0.5f, 1, 1), 0.3f);
        DotRecastNavigator navigator = new(NavigationMesh.Build(
            GeometryOf(level) with { PreparedObstacles = new Dictionary<ulong, NavigationObstacle> { [1] = crate } }, new NavigationMeshSettings()));
        int walker = navigator.AddAgentType(Walker);
        NavigationPlace place = new(crate.Center with { Y = 0 });
        Assert.IsTrue(navigator.CanStand(walker, place, 0));

        // As it comes out if the angle and the place were worked out in another way.
        Assert.IsTrue(navigator.SetObstacle(1, crate with { Center = crate.Center + new Vector3(0.001f), YawRadians = 0.3f - MathF.Tau }));
        navigator.SetClosed(1, true);
        navigator.RemoveObstacle(1);
        Assert.IsFalse(navigator.CanStand(walker, place, 0));
        navigator.SetClosed(1, false);
        Assert.IsTrue(navigator.CanStand(walker, place, 0));

        Assert.IsTrue(navigator.SetObstacle(1, crate));
        Assert.IsFalse(navigator.SetObstacle(1, crate with { Center = crate.Center + new Vector3(3, 0, 0) }));
        Assert.IsTrue(navigator.CanStand(walker, place, 0));
    }

    [TestMethod]
    public void WhoeverStandsOnTheBorderOfClosedGroundIsKeptOutOfIt()
    {
        DotRecastNavigator navigator = new(NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = [new(-1.5f, 0, -20), new(-1.5f, 0, 20), new(1.5f, 0, 20), new(1.5f, 0, -20)],
                Triangles = [0, 1, 2, 0, 2, 3],
                TriangleLayers = [1, 1],
            },
            new NavigationMeshSettings()));
        int walker = navigator.AddAgentType(Walker);
        navigator.SetObstacle(1, new(new(-0.49514917f, 1.5f, 0), new(1.9f, 3, 0.3f), 50 * MathF.PI / 180));
        NavigationPlace corner = new(new(-0.13659108f, 0.05f, -1.3552772f));
        NavigationPlace closed = new(new(-0.0698f, 0.05f, -0.9609f));
        Assert.IsTrue(navigator.CanStand(walker, corner, 0));
        Assert.IsFalse(navigator.CanStand(walker, closed, 0));

        Assert.IsTrue(navigator.CanStand(walker, navigator.MoveAlong(walker, corner, closed.Position), 0));
        Assert.IsFalse(navigator.IsClear(walker, [corner, closed]));
    }

    [TestMethod]
    [DataRow(1f, 1f, 1.1f, DisplayName = "crate")]
    [DataRow(1f, 1f, 3f, DisplayName = "crate from farther away")]
    [DataRow(8f, 0.4f, 1.1f, DisplayName = "closed door with a way around")]
    public void APathToWithinRangeOfClosedGroundEndsOnTheSideOfItsStart(float width, float depth, float range)
    {
        DotRecastNavigator navigator = new(NavigationMesh.Build(
            new NavigationGeometry { Vertices = [new(-12, 0, -12), new(-12, 0, 12), new(12, 0, 12), new(12, 0, -12)], Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] },
            new NavigationMeshSettings()));
        int walker = navigator.AddAgentType(Walker);
        NavigationPlace middle = new(new(0.03f, 0, 0.02f));
        navigator.SetObstacle(1, new(middle.Position + new Vector3(0, 0.5f, 0), new(width, 1, depth), 0));
        List<NavigationPlace> corners = [];
        for (int direction = 0; direction < 12; direction++)
        {
            (float sin, float cos) = MathF.SinCos((direction * MathF.Tau / 12) + 0.1f);
            Vector3 start = middle.Position + new Vector3(5 * sin, 0, 5 * cos);
            PathResult path = navigator.FindPath(new PathRequest { AgentType = walker, Start = new(start), Goals = [middle], Range = range }, corners);
            Assert.AreEqual(PathStatus.Found, path.Status);
            Assert.IsLessThan(width > 1 ? 5.5f : 5 - range + 0.15f, path.Length, $"{direction}");
            Assert.IsGreaterThan(0, corners[^1].Position.Z * start.Z + (width > 1 ? 0 : corners[^1].Position.X * start.X), $"{direction}");
        }
    }

    [TestMethod]
    [DoNotParallelize]
    public void QuestionsAllocateNothing()
    {
        DotRecastNavigator navigator = new(Mesh);
        navigator.AddAgentType(Walker);
        List<NavigationPlace> corners = new(64);
        var edges = new GroundEdge[8];

        Assert.AreEqual(0, Allocations.WhenWarm(() => AskEverything(navigator, corners, edges)));
    }

    [TestMethod]
    [DataRow(2.5f, 1.8f)]
    [DataRow(0.9f, 1.8f)]
    [DataRow(0.9f, 0.6f, DisplayName = "0.9 m above, for walkers who fit below")]
    public void LineFromBelowIsNotClearToAFloorAbove(float height, float walkerHeight)
    {
        // The floor above ends 3 m from the walker, and a ramp leads up to it on the far side.
        NavigationGeometry ground = Floor(0, 32);
        int first = ground.Vertices.Count;
        DotRecastNavigator navigator = new(NavigationMesh.Build(
            ground with
            {
                Vertices = [.. ground.Vertices, new(5, height, 0), new(5, height, 8), new(14, height, 0), new(14, height, 8), new(22, 0, 0), new(22, 0, 8)],
                Triangles = [.. ground.Triangles, first, first + 1, first + 2, first + 2, first + 1, first + 3, first + 2, first + 3, first + 4, first + 4, first + 3, first + 5],
                TriangleLayers = [.. ground.TriangleLayers, .. Enumerable.Repeat(1u, 4)],
            },
            new NavigationMeshSettings { AgentHeight = walkerHeight }));
        int walker = navigator.AddAgentType(Walker with { Height = walkerHeight });
        NavigationPlace above = new(new(9, height, 4));

        Assert.IsTrue(navigator.IsClear(walker, [new(new(28, 0, 4)), above]));
        // A goal that somebody points at can lie above its ground.
        Assert.IsTrue(navigator.IsClear(walker, [new(new(28, 0, 4)), new(new(25, 0.8f, 4))]));
        Assert.IsFalse(navigator.IsClear(walker, [new(new(2, 0, 4)), above]));
    }

    [TestMethod]
    [DoNotParallelize]
    public void LineCheckAllocatesNothingAfterADoorClosesOrOpens()
    {
        NavigationObstacle door = new(new(20, 0.5f, 4), new(1, 1, 1), 0);
        DotRecastNavigator navigator = new(NavigationMesh.Build(
            Floor(0, 32) with { PreparedObstacles = new Dictionary<ulong, NavigationObstacle> { [1] = door } }, new NavigationMeshSettings()));
        int walker = navigator.AddAgentType(Walker);
        NavigationPlace[] corners = [new(new(2, 0, 4)), new(new(10, 0, 4))];
        for (int run = 0; run < 200; run++)
        {
            navigator.SetClosed(1, run % 2 == 0);
            navigator.IsClear(walker, corners);
        }
        navigator.SetClosed(1, true);

        Assert.AreEqual(0, Allocations.During(() => navigator.IsClear(walker, corners)));
    }

    [TestMethod]
    public void ALongerSearchCountsMoreNodesAndTheSameOneAsMany()
    {
        DotRecastNavigator navigator = new(NavigationMesh.Build(Floor(0, 64), new NavigationMeshSettings()));
        int walker = navigator.AddAgentType(Walker);
        long NodesTo(float x)
        {
            long before = navigator.VisitedNodes;
            navigator.FindPath(new() { AgentType = walker, Start = new(new(2, 0, 4)), Goals = [new(new(x, 0, 4))] }, []);
            return navigator.VisitedNodes - before;
        }

        long near = NodesTo(20);

        Assert.IsGreaterThan(0, near);
        Assert.IsGreaterThan(near, NodesTo(60));
        Assert.AreEqual(near, NodesTo(20));
    }

    // The count is part of the budget of a step, so it may not depend on what was searched before.
    [TestMethod]
    public void ALongSearchCountsAsManyNodesTheFirstTimeAsLater()
    {
        DotRecastNavigator navigator = new(NavigationMesh.Build(FloorWithHoles(0, 400), new NavigationMeshSettings()));
        int walker = navigator.AddAgentType(Walker);
        long CountNodes()
        {
            long before = navigator.VisitedNodes;
            PathResult found = navigator.FindPath(new() { AgentType = walker, Start = new(new(1, 0, 1)), Goals = [new(new(799, 0, 1))] }, []);
            Assert.AreEqual(PathStatus.Found, found.Status);
            return navigator.VisitedNodes - before;
        }

        long first = CountNodes();

        Assert.IsGreaterThan(256, first);
        Assert.AreEqual(first, CountNodes());
    }

    [TestMethod]
    [TestCategory("Slow")]
    public void PathOnUnevenGroundIsClearAndCanBeWalkedToItsEnd()
    {
        int found = 0;
        Parallel.For(0, 12, seed =>
        {
            Random random = new(seed);
            NavigationGeometry geometry = UnevenGround(random);
            DotRecastNavigator navigator = new(NavigationMesh.Build(geometry, new NavigationMeshSettings()));
            navigator.AddAgentType(Walker);
            List<NavigationPlace> corners = [];
            for (int i = 0; i < 200; i++)
            {
                NavigationPlace start = new(geometry.Vertices[random.Next(geometry.Vertices.Count)]);
                NavigationPlace[] goals = [new(geometry.Vertices[random.Next(geometry.Vertices.Count)])];
                PathRequest request = new() { AgentType = 0, Start = start, Goals = goals };
                if (navigator.FindPath(request, corners).Status != PathStatus.Found)
                {
                    continue;
                }
                Interlocked.Increment(ref found);
                Assert.IsTrue(
                    navigator.IsClear(0, CollectionsMarshal.AsSpan(corners)),
                    $"seed {seed}, from {start} to {goals[0]}");
                AssertIsWalkedToTheEnd(navigator, corners);
            }
        });
        Assert.IsGreaterThan(200, found);
    }

    protected override INavigator CreateNavigator(NavigationTestLevel level) => new DotRecastNavigator(Mesh);

    private static NavigationGeometry GeometryOf(NavigationTestLevel level) => new()
    {
        Vertices = level.Vertices,
        Triangles = level.Triangles,
        TriangleLayers = level.TriangleLayers,
        PreparedObstacles = level.PreparedObstacles,
    };

    private static IReadOnlyList<NavigationMesh> BuildRegions(NavigationGeometry west, NavigationGeometry east) =>
        NavigationMesh.BuildRegions(new Dictionary<string, NavigationGeometry> { ["west"] = west, ["east"] = east }, new NavigationMeshSettings());

    private static NavigationMesh Load(Stream file, string region)
    {
        file.Position = 0;
        return NavigationMesh.LoadRegion(file, region);
    }

    private static PathResult FindAcross(DotRecastNavigator navigator, int walker) => navigator.FindPath(
        new PathRequest { AgentType = walker, Start = new(new(2, 0, 4)), Goals = [new(new(30, 0, 4))], AllowNearestReachable = true }, []);

    // Flat ground from one x to another, 8 m deep.
    private static NavigationGeometry Floor(float from, float to)
    {
        Vector3[] vertices = [new(from, 0, 0), new(from, 0, 8), new(to, 0, 8), new(to, 0, 0)];
        return new() { Vertices = vertices, Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] };
    }

    // Squares of 2 m, 8 m deep in all, of which every other in the middle is missing, so that the ground has many polygons.
    private static NavigationGeometry FloorWithHoles(float from, int cells)
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        for (int i = 0; i < cells * 4; i++)
        {
            (int x, int z) = (i / 4, i % 4);
            if (z is 1 or 2 && (x + z) % 2 == 0)
            {
                continue;
            }
            Vector3 corner = new(from + (x * 2), 0, z * 2);
            int first = vertices.Count;
            vertices.AddRange([corner, corner + new Vector3(0, 0, 2), corner + new Vector3(2, 0, 2), corner + new Vector3(2, 0, 0)]);
            triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
        return new() { Vertices = vertices, Triangles = triangles, TriangleLayers = Enumerable.Repeat(1u, triangles.Count / 3).ToArray() };
    }

    // Steep slopes with bumps and holes.
    private static NavigationGeometry UnevenGround(Random random)
    {
        const int Size = 12;
        const int Cell = 3;
        List<Vector3> vertices = [];
        List<int> triangles = [];
        float tilt = random.NextSingle() - 0.5f;
        for (int i = 0; i < (Size + 1) * (Size + 1); i++)
        {
            int x = i % (Size + 1);
            int z = i / (Size + 1);
            float bump = random.Next(3) == 0 ? random.NextSingle() * Cell * 0.9f : 0;
            vertices.Add(new(x * Cell, 50 + (x * Cell * tilt) + bump, z * Cell));
            if (x < Size && z < Size && random.Next(12) != 0)
            {
                int next = i + Size + 1;
                triangles.AddRange([i, next, next + 1, i, next + 1, i + 1]);
            }
        }
        return new()
        {
            Vertices = vertices,
            Triangles = triangles,
            TriangleLayers = Enumerable.Repeat(1u, triangles.Count / 3).ToArray(),
        };
    }

    private static void AssertIsWalkedToTheEnd(DotRecastNavigator navigator, List<NavigationPlace> corners)
    {
        const float Step = 0.1f;
        NavigationPlace place = corners[0];
        foreach (NavigationPlace corner in corners)
        {
            float left = Distance(place, corner);
            while (left > 0.01f)
            {
                var target = Vector3.Lerp(place.Position, corner.Position, Math.Min(1, Step / left));
                place = navigator.MoveAlong(0, place, target);
                float now = Distance(place, corner);
                Assert.IsLessThan(left, now, $"stuck at {place} before {corner}");
                left = now;
            }
        }
    }

    private static float Distance(NavigationPlace a, NavigationPlace b) =>
        float.Hypot(a.Position.X - b.Position.X, a.Position.Z - b.Position.Z);

    private static void AskEverything(DotRecastNavigator navigator, List<NavigationPlace> corners, GroundEdge[] edges)
    {
        NavigationPlace start = new(new(5, 0, 11));
        NavigationPlace goal = new(new(5, 0, 25));
        navigator.FindPath(
            new() { AgentType = 0, Start = start, Goals = new(in goal), Range = 1, MaxLength = 20 }, corners);
        navigator.IsClear(0, CollectionsMarshal.AsSpan(corners));
        navigator.CanReach(0, start, goal, 0);
        navigator.CanStand(0, start, 1);
        navigator.TryLocate(0, start, out _);
        navigator.MoveAlong(0, start, goal.Position);
        navigator.FindEdges(0, new(new(5, 0, 13)), 3, edges);
    }

    private static List<NavigationPlace> PathAround(DotRecastNavigator navigator)
    {
        List<NavigationPlace> corners = [];
        NavigationPlace[] goals = [new(new Vector3(8, NavigationTestLevel.BridgeHeight, 7))];
        navigator.FindPath(new() { AgentType = 0, Start = new(new(5, 0, 25)), Goals = goals }, corners);
        return corners;
    }
}
