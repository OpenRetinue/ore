// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;

namespace Ore.Simulation.Tests.Movement;

[TestClass]
public sealed class PathFollowingTests
{
    private const float StepSeconds = 0.125f;
    private const float StepMeters = 0.2f;
    private const float Speed = StepMeters / StepSeconds;

    private static readonly WalkSettings Settings = new()
    {
        LeastProgressMeters = 0.05f,
        WaitSeconds = 1,
        ForceSeconds = 1,
        StallSeconds = 5,
        BlockedSeconds = 20,
        ArrivalMeters = 0,
        NearGoalMeters = 1,
        NearGoalSeconds = 0.5f,
    };

    // Everything up to here is open ground.
    private static readonly GroundUpTo Ground = new(10);

    private static readonly NavigationPlace[] Corners =
        [new(Vector3.Zero), new(new(4, 1, 0)), new(new(4, 2, 4)), new(new(0, 2, 4))];

    [TestMethod]
    public void WalkerGoesFromCornerToCornerAndArrives()
    {
        Vector3 position = Vector3.Zero;
        PathProgress progress = PathProgress.Start;
        List<Vector3> way = [];

        WalkStatus status;
        while ((status = Update(position, ref progress)) == WalkStatus.Walking && way.Count < 100)
        {
            position += PathFollowing.GetWantedVelocity(Corners, position, Speed, StepSeconds, progress) * StepSeconds;
            way.Add(position);
        }

        Assert.AreEqual(WalkStatus.Arrived, status);
        Assert.IsInRange(58, 60, way.Count, "12 m at 0.2 m a step, a little less at the corners");
        Assert.IsTrue(way.All(point => point.Y == 0), "the height is not the path's to decide");
        Assert.AreEqual(0, Vector3.Distance(new(0, 0, 4), position), 0.01f);
    }

    [TestMethod]
    [DataRow(3.85f, 0f, 2, DisplayName = "Within a step")]
    [DataRow(5f, -2f, 2, DisplayName = "Pushed past it")]
    [DataRow(3f, -2f, 1, DisplayName = "Pushed aside before it")]
    public void WalkerLeavesOutACornerThatItHasPassed(float x, float z, int next)
    {
        PathProgress progress = PathProgress.Start;

        Update(new(x, 0, z), ref progress);

        Assert.AreEqual(next, progress.NextCorner);
    }

    [TestMethod]
    public void WalkerThatIsPushedAgainstTheWallBesideACornerGoesBackToIt()
    {
        PathProgress progress = PathProgress.Start;

        PathFollowing.Update(
            new GroundUpTo(4.5f), 0, Corners, new(new(5, 0, -2)), StepMeters, StepSeconds, Settings, ref progress);

        Assert.AreEqual(1, progress.NextCorner);
    }

    // The way on is clear from the corner, and not from 10 cm before it.
    [TestMethod]
    public void WalkerTurnsAtACornerOnlyWhereTheWayIsClear()
    {
        GroundFrom ground = new(4);
        NavigationPlace[] corners = [new(Vector3.Zero), new(new(4, 0, 0)), new(new(4, 0, 4))];
        NavigationPlace place = new(new(3.9f, 0, 0));
        PathProgress progress = PathProgress.Start;

        PathFollowing.Update(ground, 0, corners, place, StepMeters, StepSeconds, Settings, ref progress);
        Assert.AreEqual(1, progress.NextCorner);

        Vector3 wanted = PathFollowing.GetWantedVelocity(corners, place.Position, Speed, StepSeconds, progress);
        place = PathFollowing.Move(ground, 0, place, wanted, wanted, StepSeconds);
        Assert.AreEqual(0, Vector3.Distance(corners[1].Position, place.Position), 1e-4f, "no farther than the corner");
        place = new(new(3.995f, 0, 0));
        PathFollowing.Update(ground, 0, corners, place, StepMeters, StepSeconds, Settings, ref progress);
        Assert.AreEqual(2, progress.NextCorner, "half a centimetre before it is at it");
    }

    [TestMethod]
    public void WalkerDoesNotCutTheCornerOfDearGround()
    {
        NavigationPlace[] corners = [new(Vector3.Zero), new(new(4, 0, 0)), new(new(4, 0, 4))];
        PathProgress progress = PathProgress.Start;

        PathFollowing.Update(new DearUpTo(4), 0, corners, new(new(3.9f, 0, 0)), StepMeters, StepSeconds, Settings, ref progress);

        Assert.AreEqual(1, progress.NextCorner);
    }

    [TestMethod]
    public void WalkerThatIsPushedBackBehindAWallNeedsANewPath()
    {
        GroundUpTo ground = new(3);
        PathProgress progress = new(2, float.MaxValue, 0);
        List<WalkStatus> statuses = [];

        for (int step = 0; step < 10; step++)
        {
            statuses.Add(PathFollowing.Update(
                ground, 0, Corners, new(new(2, 0, 0)), StepMeters, StepSeconds, Settings, ref progress));
        }

        Assert.AreEqual(8, statuses.IndexOf(WalkStatus.OffPath), "after its wait of 1 s, before it pushes");
    }

    [TestMethod]
    public void GoalBehindAWallIsNotReached()
    {
        PathProgress progress = PathProgress.Start;

        for (int step = 0; step < 10; step++)
        {
            Assert.AreEqual(WalkStatus.Walking, Update(new(0, 0, 3.9f), ref progress));
        }
    }

    [TestMethod]
    public void GoalIsNotPassedButReached()
    {
        PathProgress progress = new(3, float.MaxValue, 0);

        Assert.AreEqual(WalkStatus.Walking, Update(new(-3, 0, 5), ref progress));
        Assert.IsGreaterThan(0, PathFollowing.GetWantedVelocity(Corners, new(-3, 0, 5), 2, StepSeconds, progress).X);
        Assert.AreEqual(WalkStatus.Arrived, Update(new(-0.005f, 0, 4.005f), ref progress));
        Assert.AreEqual(WalkStatus.Walking, Update(new(0.3f, 0, 4), ref progress));
        Assert.AreEqual(WalkStatus.Arrived, PathFollowing.Update(
            Ground, 0, Corners, new(new(0.3f, 0, 4)), StepMeters, StepSeconds, Settings with { ArrivalMeters = 0.4f }, ref progress));
    }

    [TestMethod]
    public void WalkerThatIsStuckWaitsAndPushesByTurnsAndThenGivesUp()
    {
        Vector3 position = new(1, 0, 0);
        PathProgress progress = PathProgress.Start;
        string way = "";

        while (Update(position, ref progress) == WalkStatus.Walking && way.Length < 100)
        {
            way += PathFollowing.ForcesItsWay(progress, Settings) ? "P" : "w";
            // Moving to and fro a little is not coming forward.
            position.X = 1 + (way.Length % 2 * 0.04f);
        }

        Assert.AreEqual(
            "wwwwwwww" + "PPPPPPPP" + "wwwwwwww" + "PPPPPPPP" + "wwwwwwww", way, "5 s of 8 steps each");
    }

    // Each new path begins with a corner beside the walker, and the goal moves.
    [TestMethod]
    public void WalkerThatIsStuckPushesAlsoWhenItOftenGetsANewPath()
    {
        Vector3 position = new(4, 0, 1);
        NavigationPlace[] corners = Corners;
        PathProgress progress = PathProgress.Start with { NextCorner = 2 };
        string way = "";

        for (int step = 1; step <= 16; step++)
        {
            PathFollowing.Update(
                Ground, 0, corners, new(position), StepMeters, StepSeconds, Settings, ref progress);
            way += PathFollowing.ForcesItsWay(progress, Settings) ? "P" : "w";
            if (step % 3 == 0)
            {
                NavigationPlace[] path =
                    [new(position), new(new(4.1f, 0, 1)), new(new(4, 0, 4)), new(new(step % 2 * 3, 0, 4))];
                progress = PathFollowing.ContinueOnNewPath(progress, corners, path, position);
                corners = path;
            }
        }

        Assert.AreEqual("wwwwwwww" + "PPPPPPPP", way);
        Assert.AreEqual(PathProgress.Start, PathFollowing.ContinueOnNewPath(progress, [], Corners, position));
    }

    [TestMethod]
    [DataRow(0.1f, 0.1f, false, DisplayName = "Back around the corner that it slid behind")]
    [DataRow(5f, 0.4f, true, DisplayName = "On a detour")]
    public void WalkerWithALongerPathComesForwardOnlyOnADetour(float corner, float walked, bool comesForward)
    {
        GroundUpTo ground = new(float.PositiveInfinity);
        NavigationPlace[] corners = [new(Vector3.Zero), new(new(4, 0, 0))];
        NavigationPlace[] path = [new(Vector3.Zero), new(new(0, 0, corner)), new(new(4, 0, 0))];
        PathProgress progress = PathProgress.Start;
        for (int step = 0; step < 4; step++)
        {
            PathFollowing.Update(
                ground, 0, corners, new(Vector3.Zero), StepMeters, StepSeconds, Settings, ref progress);
        }

        progress = PathFollowing.ContinueOnNewPath(progress, corners, path, Vector3.Zero);
        PathFollowing.Update(ground, 0, path, new(new(0, 0, walked)), StepMeters, StepSeconds, Settings, ref progress);

        Assert.AreEqual(comesForward, progress.StalledSeconds == 0);
    }

    [TestMethod]
    public void WalkerThatStaysInOnePlaceGivesUpWhateverItsPathsSay()
    {
        PathProgress progress = PathProgress.Start;
        WalkStatus status = WalkStatus.Walking;
        int step = 0;

        for (; status == WalkStatus.Walking && step < 1000; step++)
        {
            progress = progress with { LeastMetersLeft = float.MaxValue };
            status = Update(new(0, 0, step % 2 * 0.5f), ref progress);
        }

        Assert.AreEqual(WalkStatus.Stalled, status);
        Assert.AreEqual(Settings.BlockedSeconds, step * StepSeconds);
    }

    [TestMethod]
    public void WalkerThatFollowsSomebodyAsSlowAsItselfIsNotStuck()
    {
        Vector3 position = Vector3.Zero;
        GroundUpTo ground = new(float.PositiveInfinity);
        NavigationPlace[] corners = [new(position), new(new(2, 0, 0))];
        PathProgress progress = PathProgress.Start;

        for (int step = 0; step < 100; step++)
        {
            Assert.AreEqual(WalkStatus.Walking, PathFollowing.Update(
                ground, 0, corners, new(position), StepMeters, StepSeconds, Settings, ref progress));
            Assert.IsFalse(PathFollowing.ForcesItsWay(progress, Settings));
            position.X += Settings.LeastProgressMeters / 4;
            NavigationPlace[] path = [new(position), new(position with { X = position.X + 2 })];
            progress = PathFollowing.ContinueOnNewPath(progress, corners, path, position);
            corners = path;
        }
    }

    [TestMethod]
    public void WalkerThatComesForwardDoesNotGiveUp()
    {
        Vector3 position = Vector3.Zero;
        PathProgress progress = PathProgress.Start;

        // One small step forward in less than the time after which it would push.
        for (int step = 0; step < 100; step++)
        {
            Assert.AreEqual(WalkStatus.Walking, Update(position, ref progress));
            Assert.IsFalse(PathFollowing.ForcesItsWay(progress, Settings));
            position.X += step % 7 == 0 ? 0.06f : 0;
        }
    }

    [TestMethod]
    public void WalkerStopsWhenSomebodyStandsOnTheGoal()
    {
        PathProgress progress = new(3, float.MaxValue, 0);
        int steps = 0;

        while (Update(new(0.7f, 0, 4), ref progress) == WalkStatus.Walking && steps < 100)
        {
            steps++;
        }

        Assert.AreEqual(WalkStatus.StoppedNearGoal, Update(new(0.7f, 0, 4), ref progress));
        Assert.AreEqual(4, steps);
    }

    [TestMethod]
    public void WalkerWhoIsPushedAwayNearTheGoalComesBackToIt()
    {
        PathProgress progress = new(3, float.MaxValue, 0);
        for (float x = 0.7f; x < 3; x += 2 * StepMeters)
        {
            Assert.AreEqual(WalkStatus.Walking, Update(new(x, 0, 4), ref progress));
        }

        for (float x = 3; x > 0.1f; x -= 2 * StepMeters)
        {
            Assert.AreEqual(WalkStatus.Walking, Update(new(x, 0, 4), ref progress), $"{x} m from the goal");
        }
    }

    [TestMethod]
    public void WalkerWhoIsJostledAtTheEdgeOfTheGoalStopsAtTheNextMomentInside()
    {
        PathProgress progress = new(3, float.MaxValue, 0);
        foreach (float x in (float[])[0.9f, 1.2f, 1.2f, 1.2f, 1.2f])
        {
            Assert.AreEqual(WalkStatus.Walking, Update(new(x, 0, 4), ref progress));
        }

        Assert.AreEqual(WalkStatus.StoppedNearGoal, Update(new(0.95f, 0, 4), ref progress));
    }

    [TestMethod]
    public void WalkerWhoGivesUpBesideTheGoalHasStoppedNearIt()
    {
        PathProgress progress = new(3, 0.5f, Settings.StallSeconds);

        Assert.AreEqual(WalkStatus.StoppedNearGoal, Update(new(0.7f, 0, 4), ref progress));
    }

    [TestMethod]
    public void AvoidanceDoesNotTakeAWalkerOffTheGround()
    {
        GroundUpTo navigator = new(1);
        NavigationPlace place = new(new(0.95f, 0, 0));
        Vector3 wanted = new(0, 0, Speed);

        NavigationPlace inside = PathFollowing.Move(navigator, 0, place, new(-Speed, 0, 0), wanted, StepSeconds);
        NavigationPlace outside = PathFollowing.Move(navigator, 0, place, new(Speed, 0, 0), wanted, StepSeconds);

        Assert.AreEqual(0, Vector3.Distance(new(0.75f, 0, 0), inside.Position), 1e-4f);
        Assert.AreEqual(0, Vector3.Distance(new(0.95f, 0, 0.2f), outside.Position), 1e-4f);
    }

    [TestMethod]
    [DoNotParallelize]
    public void WalkingAllocatesNothing()
    {
        Assert.AreEqual(0, Allocations.WhenWarm(Walk));

        // Past a corner, and then stuck until the navigator is asked.
        static void Walk()
        {
            PathProgress progress = PathProgress.Start;
            for (int step = 0; step < 20; step++)
            {
                Update(new(5, 0, -2), ref progress);
            }
        }
    }

    [TestMethod]
    public void PathThatWasNotBegunIsRefused()
    {
        PathProgress progress = default;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Update(Vector3.Zero, ref progress));
    }

    private static WalkStatus Update(Vector3 position, ref PathProgress progress) =>
        PathFollowing.Update(Ground, 0, Corners, new(position), StepMeters, StepSeconds, Settings, ref progress);

    // The way on is clear only from a border on.
    private sealed class GroundFrom(float x) : GroundUpTo(float.PositiveInfinity)
    {
        public override bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners)
        {
            foreach (NavigationPlace corner in corners)
            {
                if (corner.Position.X < x)
                {
                    return false;
                }
            }
            return true;
        }
    }

    // Off the line from the start to the corner, a metre costs three up to a border.
    private sealed class DearUpTo(float x) : GroundUpTo(float.PositiveInfinity), INavigator
    {
        bool INavigator.IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners, out float cost)
        {
            cost = 0;
            for (int i = 1; i < corners.Length; i++)
            {
                (Vector3 from, Vector3 to) = (corners[i - 1].Position, corners[i].Position);
                cost += Vector3.Distance(from, to) * (from.X < x && to.Z > 0 ? 3 : 1);
            }
            return true;
        }
    }

    // Ground on one side of a straight border.
    private class GroundUpTo(float x) : INavigator
    {
        public long Revision => 0;

        public NavigationPlace MoveAlong(int agentType, NavigationPlace start, Vector3 target) =>
            new(target with { X = Math.Min(x, target.X) });

        public int AddAgentType(NavigationAgentType agentType) => throw new NotSupportedException();

        public bool TryLocate(int agentType, NavigationPlace place, out NavigationPlace ground) =>
            throw new NotSupportedException();

        public bool CanStand(int agentType, NavigationPlace place, float radius) => throw new NotSupportedException();

        public bool CanReach(int agentType, NavigationPlace start, NavigationPlace goal, float range) =>
            throw new NotSupportedException();

        public PathResult FindPath(in PathRequest request, List<NavigationPlace> corners) =>
            throw new NotSupportedException();

        public virtual bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners)
        {
            foreach (NavigationPlace corner in corners)
            {
                if (corner.Position.X > x)
                {
                    return false;
                }
            }
            return true;
        }

        public void AddHeights(int agentType, List<NavigationPlace> corners) =>
            throw new NotSupportedException();

        public int FindEdges(int agentType, NavigationPlace place, float radius, Span<GroundEdge> edges) =>
            throw new NotSupportedException();

        public bool SetObstacle(ulong key, in NavigationObstacle obstacle) => throw new NotSupportedException();

        public bool RemoveObstacle(ulong key) => throw new NotSupportedException();

        public void SetClosed(ulong key, bool closed) => throw new NotSupportedException();
    }
}
