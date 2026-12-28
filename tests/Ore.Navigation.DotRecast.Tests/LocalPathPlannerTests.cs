// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation.DotRecast.Tests;

[TestClass]
public sealed class LocalPathPlannerTests
{
    private const float Radius = 0.4f;
    private const float Height = 1.8f;
    private const float StepSeconds = 0.1f;
    private const float HalfDoor = 1.5f;

    private static readonly (int X, int Z)[] Sides = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    private static readonly int[] QuadCorners = [0, 1, 2, 0, 2, 3];

    private readonly List<NavigationPlace> _way = [];

    [TestMethod]
    public void WayLeadsThroughTheOneGapInARing()
    {
        DotRecastNavigator navigator = NavigatorOn(Ground(0, 0));
        LocalPathPlanner planner = new(navigator);
        for (int turn = 0; turn < 12; turn++)
        {
            AvoidanceAgent[] ring = Ring(gapAt: turn * MathF.Tau / 24, gapMeters: 0.9f, height: 0);
            LocalPathProgress progress = LocalPathProgress.Start;

            Assert.AreEqual(
                LocalPathStatus.Found, Plan(planner, [At(0, -6), At(0, 0)], ring, ref progress), $"turn {turn}");
            AssertWayIsFree(navigator, At(0, 0), ring);
        }
    }

    [TestMethod]
    [DataRow(-6, 0)]
    [DataRow(-3.9f, -3, DisplayName = "To a place in the ring, from where nothing is free before it")]
    [DataRow(-6, -3, 3, DisplayName = "To within a range where they stand on all sides")]
    public void ClosedRingHasNoWay(float from, float to, float range = 0)
    {
        LocalPathPlanner planner = new(NavigatorOn(Ground(0, 0)));
        LocalPathProgress progress = LocalPathProgress.Start;

        LocalPathStatus status = Plan(
            planner, [At(0, from), At(0, to)], Ring(gapAt: 0, gapMeters: 0, height: 0), ref progress, Vector3.Zero, range);

        Assert.AreEqual(LocalPathStatus.NoWay, status);
        Assert.IsEmpty(_way);
    }

    [TestMethod]
    public void RingOnABridgeAboveIsNotInTheWay()
    {
        LocalPathPlanner planner = new(NavigatorOn(Ground(0, 0), Ground(3, 3)));
        LocalPathProgress progress = LocalPathProgress.Start;

        LocalPathStatus status = Plan(
            planner, [At(0, -6), At(0, 0)], Ring(gapAt: 0, gapMeters: 0, height: 3), ref progress);

        Assert.AreEqual(LocalPathStatus.Clear, status);
    }

    [TestMethod]
    public void EdgesOfABridgeAboveAreNotInTheWay()
    {
        // A ramp joins the bridge to the ground, so its edges are among those nearby.
        LocalPathPlanner planner = new(NavigatorOn(
            Ground(0, 0), Quad(-9, -9, -6, -1.5f, 0, 3), Quad(-9, -1.5f, 6, 1.5f, 3, 3)));
        LocalPathProgress progress = LocalPathProgress.Start;

        LocalPathStatus status = Plan(
            planner, [At(0, -6), At(0, 6)], [Standing(new(0, 0, -3))], ref progress);

        Assert.AreEqual(LocalPathStatus.Found, status);
        Assert.IsLessThan(13, LengthOfWay());
    }

    [TestMethod]
    public void SomebodyFarUpASlopeIsInTheWay()
    {
        const float Rise = 0.55f;
        LocalPathPlanner planner = new(NavigatorOn(Ground(-10 * Rise, 10 * Rise)));
        LocalPathProgress progress = LocalPathProgress.Start;

        LocalPathStatus status = Plan(
            planner,
            [At(0, -4, -4 * Rise), At(0, 4, 4 * Rise)],
            [Standing(new(0, -0.2f * Rise, -0.2f))],
            ref progress);

        Assert.AreEqual(LocalPathStatus.Found, status);
    }

    [TestMethod]
    public void WayLeadsThroughTheNearDoorIfThatHasRoom()
    {
        DotRecastNavigator navigator = NavigatorOn(
            Quad(-10, -10, 10, -0.2f),
            Quad(-HalfDoor, -0.2f, HalfDoor, 0.2f),
            Quad(-8, -0.2f, -6, 0.2f),
            Quad(-10, 0.2f, 10, 10));
        LocalPathPlanner planner = new(navigator);
        int blocked = 0;
        for (int seed = 0; seed < 200; seed++)
        {
            AvoidanceAgent[] people = PeopleAtDoor(new(seed), navigator);
            LocalPathProgress progress = LocalPathProgress.Start;
            LocalPathStatus status = Plan(planner, [At(0, -4), At(0, 4)], people, ref progress);
            Assert.AreNotEqual(LocalPathStatus.NoWay, status, $"seed {seed}");
            if (status == LocalPathStatus.Found)
            {
                blocked++;
                AssertWayIsFree(navigator, At(0, 4), people);
                Assert.IsTrue(LengthOfWay() < 12 || !CanPass(navigator, people), $"seed {seed}");
            }
        }
        Assert.IsGreaterThan(50, blocked);
    }

    [TestMethod]
    [DataRow(false, false, true)]
    [DataRow(true, false, true, DisplayName = "Each path ends somewhere else near the goal")]
    [DataRow(true, true, false)]
    public void WalkToAndFroEndsUnlessTheGoalMoves(bool pathEndMoves, bool goalMoves, bool ends)
    {
        LocalPathPlanner planner = new(NavigatorOn(Ground(0, 0)));
        AvoidanceAgent[] people = [Standing(Vector3.Zero)];
        LocalPathProgress progress = LocalPathProgress.Start;
        bool hasEnded = false;
        for (int turn = 0; turn < 40 && !hasEnded; turn++)
        {
            NavigationPlace[] path = [At(0, turn % 2 == 0 ? -2 : -3.5f), At(pathEndMoves ? turn * 0.02f : 0, 4)];
            Vector3 goal = new(goalMoves ? turn * 0.02f : 0, 0, 4);
            hasEnded = Plan(planner, path, people, ref progress, goal) == LocalPathStatus.Stalled;
        }

        Assert.AreEqual(ends, hasEnded);
    }

    [TestMethod]
    public void WalkToAndFroInASmallSpaceEndsAfterAWhile()
    {
        LocalPathPlanner planner = new(NavigatorOn(Ground(0, 0)));
        AvoidanceAgent[] people = [Standing(Vector3.Zero)];
        LocalPathProgress progress = LocalPathProgress.Start;
        int steps = 0;
        while (steps < 200 / StepSeconds
            && Plan(planner, [At(0, steps % 2 == 0 ? -2 : -2.5f), At(0, 4)], people, ref progress) != LocalPathStatus.Stalled)
        {
            steps++;
        }

        // A step in which the planner is asked twice counts twice.
        Assert.IsInRange(25, 60, steps * StepSeconds);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "With a wall between the walker and the nearer end")]
    public void WayEndsElsewhereWithinTheRangeIfSomebodyStandsAtItsEnd(bool hasWall)
    {
        DotRecastNavigator navigator = hasWall
            ? NavigatorOn(Quad(-10, -10, 0.4f, 10), Quad(0.6f, -10, 10, 10))
            : NavigatorOn(Ground(0, 0));
        AvoidanceAgent[] people = [Standing(new(-0.1f, 0, -1.5f))];
        LocalPathProgress progress = LocalPathProgress.Start;

        LocalPathStatus status = Plan(new(navigator), [At(0, -6), At(0, -1.5f)], people, ref progress, Vector3.Zero, range: 1.5f);

        Assert.AreEqual(LocalPathStatus.Found, status);
        Assert.IsLessThanOrEqualTo(1.5f, Vector3.Distance(_way[^1].Position with { Y = 0 }, Vector3.Zero));
        Assert.AreEqual(hasWall, _way[^1].Position.X < 0);
        AssertWayIsFree(navigator, _way[^1], people);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OtherEndIsKeptUntilSomebodyStandsThere(bool isTaken)
    {
        LocalPathPlanner planner = new(NavigatorOn(Ground(0, 0)));
        AvoidanceAgent first = Standing(new(-0.1f, 0, -1.5f));
        LocalPathProgress progress = LocalPathProgress.Start;
        Plan(planner, [At(0, -6), At(0, -1.5f)], [first], ref progress, Vector3.Zero, range: 1.5f);
        Vector3 end = _way[^1].Position;
        // On the way, and so that the other side would be nearer now.
        AvoidanceAgent second = Standing(isTaken ? end : new(1, 0, -3.5f));

        LocalPathStatus status = Ask(planner, [At(0.2f, -4.5f), new(end)], [first, second], ref progress, Vector3.Zero, range: 1.5f);

        Assert.AreEqual(isTaken ? LocalPathStatus.OffPath : LocalPathStatus.Found, status);
        Assert.IsTrue(isTaken || Vector3.Distance(end, _way[^1].Position) < 0.01f);
    }

    [TestMethod]
    [DoNotParallelize]
    public void PlanningAllocatesNothing()
    {
        LocalPathPlanner planner = new(NavigatorOn(Ground(0, 0)));
        AvoidanceAgent[] ring = Ring(gapAt: 0, gapMeters: 0.9f, height: 0);
        NavigationPlace[] path = [At(0, -6), At(0, 0)];
        LocalPathProgress progress = LocalPathProgress.Start;

        Assert.AreEqual(0, Allocations.WhenWarm(() =>
        {
            progress = LocalPathProgress.Start;
            Plan(planner, path, ring, ref progress);
        }));
    }

    // Asks again after the answer that the path is outdated, as a walker does with its new path.
    private LocalPathStatus Plan(
        LocalPathPlanner planner,
        NavigationPlace[] path,
        AvoidanceAgent[] people,
        ref LocalPathProgress progress,
        Vector3? goal = null,
        float range = 0)
    {
        LocalPathStatus status = Ask(planner, path, people, ref progress, goal, range);
        return status == LocalPathStatus.OffPath ? Ask(planner, path, people, ref progress, goal, range) : status;
    }

    private LocalPathStatus Ask(
        LocalPathPlanner planner,
        NavigationPlace[] path,
        AvoidanceAgent[] people,
        ref LocalPathProgress progress,
        Vector3? goal,
        float range)
    {
        LocalPathRequest request = new()
        {
            AgentType = 0,
            Place = path[0],
            Radius = Radius,
            Height = Height,
            Goal = goal ?? path[^1].Position,
            Range = range,
            RangeCenter = goal ?? path[^1].Position,
            NextCorner = 1,
            StepSeconds = StepSeconds,
        };
        return planner.Update(request, path, people, ref progress, _way);
    }

    private float LengthOfWay() =>
        _way.Zip(_way.Skip(1), (from, to) => Vector3.Distance(from.Position, to.Position)).Sum();

    private void AssertWayIsFree(DotRecastNavigator navigator, NavigationPlace goal, AvoidanceAgent[] people)
    {
        Vector3 end = _way[^1].Position with { Y = goal.Position.Y };
        Assert.IsLessThan(0.01f, Vector3.Distance(goal.Position, end));
        for (int corner = 1; corner < _way.Count; corner++)
        {
            Assert.IsTrue(navigator.IsClear(0, [_way[corner - 1], _way[corner]]));
            for (int part = 0; part <= 20; part++)
            {
                Vector3 place = Vector3.Lerp(_way[corner - 1].Position, _way[corner].Position, part / 20f);
                Assert.IsGreaterThan(2 * Radius, people.Min(other => Vector3.Distance(other.Position, place)));
            }
        }
    }

    // Fills the ground from the start, with 5 cm to spare on each side.
    private static bool CanPass(DotRecastNavigator navigator, AvoidanceAgent[] people)
    {
        const int Size = 160;
        const float Spacing = 0.05f;
        HashSet<(int X, int Z)> seen = [(Size / 2, 0)];
        Queue<(int X, int Z)> open = new(seen);
        while (open.TryDequeue(out (int X, int Z) cell))
        {
            if (cell.Z == Size)
            {
                return true;
            }
            foreach ((int x, int z) in Sides)
            {
                (int X, int Z) next = (cell.X + x, cell.Z + z);
                Vector3 place = new((next.X * Spacing) - 4, 0, (next.Z * Spacing) - 4);
                if (next.X is >= 0 and <= Size
                    && next.Z is >= 0 and <= Size
                    && seen.Add(next)
                    && people.All(other => Vector3.Distance(other.Position, place) > (2 * Radius) + 0.05f)
                    && navigator.CanStand(0, new(place), 0))
                {
                    open.Enqueue(next);
                }
            }
        }
        return false;
    }

    private static AvoidanceAgent[] PeopleAtDoor(Random random, DotRecastNavigator navigator)
    {
        List<AvoidanceAgent> people = [];
        int count = 1 + random.Next(4);
        while (people.Count < count)
        {
            Vector3 place = new((random.NextSingle() - 0.5f) * 3, 0, (random.NextSingle() - 0.5f) * 3);
            if (navigator.CanStand(0, new(place), 0)
                && people.TrueForAll(other => Vector3.Distance(other.Position, place) > 2 * Radius))
            {
                people.Add(Standing(place));
            }
        }
        return [.. people];
    }

    // A ring of 3 m around the origin, so dense that the gap is the only way in.
    private static AvoidanceAgent[] Ring(float gapAt, float gapMeters, float height)
    {
        const float Distance = 3;
        float gap = 2 * MathF.Asin(((2 * Radius) + gapMeters) / (2 * Distance));
        int parts = (int)((MathF.Tau - gap) / (2 * MathF.Asin(Radius / Distance)));
        return
        [
            .. Enumerable.Range(0, parts + 1).Select(i =>
            {
                float angle = gapAt + (gap / 2) + (i * (MathF.Tau - gap) / parts);
                return Standing(new(MathF.Sin(angle) * Distance, height, MathF.Cos(angle) * Distance));
            }),
        ];
    }

    private static AvoidanceAgent Standing(Vector3 place) => new()
    {
        Position = place,
        Radius = Radius,
        Velocity = Vector3.Zero,
        WantedVelocity = Vector3.Zero,
        KeepsPlace = true,
    };

    private static NavigationPlace At(float x, float z, float height = 0) => new(new(x, height, z));

    private static Vector3[] Ground(float from, float to) => Quad(-10, -10, 10, 10, from, to);

    private static Vector3[] Quad(float x0, float z0, float x1, float z1, float from = 0, float to = 0) =>
        [new(x0, from, z0), new(x0, to, z1), new(x1, to, z1), new(x1, from, z0)];

    private static DotRecastNavigator NavigatorOn(params Vector3[][] quads)
    {
        NavigationGeometry geometry = new()
        {
            Vertices = [.. quads.SelectMany(quad => quad)],
            Triangles =
            [
                .. Enumerable.Range(0, quads.Length)
                    .SelectMany(i => QuadCorners.Select(corner => (4 * i) + corner)),
            ],
            TriangleLayers = [.. Enumerable.Repeat(1u, 2 * quads.Length)],
        };
        DotRecastNavigator navigator = new(NavigationMesh.Build(geometry, new NavigationMeshSettings()));
        navigator.AddAgentType(new() { Radius = Radius, Height = Height, StandingLayers = 1, PathLayers = 1 });
        return navigator;
    }
}
