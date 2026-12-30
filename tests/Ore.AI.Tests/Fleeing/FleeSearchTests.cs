// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Fleeing;
using Ore.Navigation;

namespace Ore.AI.Tests.Fleeing;

[TestClass]
public sealed class FleeSearchTests
{
    private static readonly FleeSettings Settings = new() { Distance = 8, LeastDistance = 2, SafeDistance = 4 };

    [TestMethod]
    public void OnOpenGroundTheyRunStraightAway()
    {
        Assert.AreEqual(FleeAnswer.Run, Find(new Room(50, 50), new(0, 0), new(-1, 0), out Vector2 goal));

        Assert.AreEqual(0, Vector2.Distance(new(8, 0), goal), 0.01f);
    }

    [TestMethod]
    public void BeforeAWallTheyTakeTheLongWayBesideItAndNotAShortOneTowardsIt()
    {
        Assert.AreEqual(FleeAnswer.Run, Find(new Room(1, 50), new(0, 0), new(-1, 0), out Vector2 goal));

        Assert.AreEqual(0, goal.X, 0.01f);
        Assert.AreEqual(8, Math.Abs(goal.Y), 0.01f);
    }

    [TestMethod]
    public void WhoeverIsHemmedInRunsPastADangerThatIsNear()
    {
        Corridor dead = new(-20, 1);

        Assert.AreEqual(FleeAnswer.Run, Find(dead, new(0, 0), new(-1, 0), out Vector2 goal));

        Assert.AreEqual(0, Vector2.Distance(new(-8, 0), goal), 0.01f);
    }

    [TestMethod]
    public void WhoeverIsHemmedInStaysWhileTheDangerIsFar()
    {
        Assert.AreEqual(FleeAnswer.Stay, Find(new Corridor(-20, 1), new(0, 0), new(-5, 0), out Vector2 goal));

        Assert.AreEqual(Vector2.Zero, goal);
    }

    [TestMethod]
    public void InAHoleWithTheDangerTheyAreCornered() =>
        Assert.AreEqual(FleeAnswer.Cornered, Find(new Room(1, 1), new(0, 0), new(-0.5f, 0), out _));

    [TestMethod]
    public void PlaceThatIsNotAcceptableIsLeftOut()
    {
        Assert.AreEqual(
            FleeAnswer.Run,
            Find(new Room(50, 50), new(0, 0), new(-1, 0), out Vector2 goal, place => place.Position.X < 7));

        Assert.IsLessThan(7, goal.X);
        Assert.IsGreaterThan(0, goal.X);
    }

    [TestMethod]
    public void TheGivenSideIsTriedFirst()
    {
        Find(new Room(1, 50), new(0, 0), new(-1, 0), out Vector2 right, turnsRightFirst: true);
        Find(new Room(1, 50), new(0, 0), new(-1, 0), out Vector2 left, turnsRightFirst: false);

        Assert.AreEqual(0, Vector2.Distance(left, right with { Y = -right.Y }), 0.01f);
        // They run towards +X, and to the right of that is +Z.
        Assert.IsGreaterThan(0, right.Y);
    }

    [TestMethod]
    public void WhoeverStandsOnTheDangerRunsBackwards()
    {
        Assert.AreEqual(FleeAnswer.Run, Find(new Room(50, 50), new(0, 0), new(0, 0), out Vector2 goal));

        Assert.AreEqual(0, Vector2.Distance(new(0, -8), goal), 0.01f);
    }

    private static FleeAnswer Find(
        INavigator ground, Vector2 from, Vector2 danger, out Vector2 goal, Func<NavigationPlace, bool>? isAcceptable = null,
        bool turnsRightFirst = true)
    {
        NavigationPlace start = new(new(from.X, 0, from.Y));
        FleeAnswer answer = FleeSearch.Find(
            target => ground.MoveAlong(0, start, target), start, Vector3.UnitZ, new(danger.X, 0, danger.Y), turnsRightFirst, Settings,
            isAcceptable, out NavigationPlace place);
        goal = new(place.Position.X, place.Position.Z);
        return answer;
    }

    private sealed class Room(float x, float z) : StraightGround(new(-x, -z), new(x, z));

    private sealed class Corridor(float start, float end) : StraightGround(new(start, -0.5f), new(end, 0.5f));

    // Open ground in a rectangle. A walk ends at its border.
    private abstract class StraightGround(Vector2 min, Vector2 max) : INavigator
    {
        private readonly Vector2 _min = min;
        private readonly Vector2 _max = max;

        public long Revision => 0;

        public NavigationPlace MoveAlong(int agentType, NavigationPlace start, Vector3 target)
        {
            Vector3 way = target - start.Position;
            float share = 1;
            Limit(start.Position.X, way.X, _min.X, _max.X, ref share);
            Limit(start.Position.Z, way.Z, _min.Y, _max.Y, ref share);
            return new(start.Position + (way * share));
        }

        public int AddAgentType(NavigationAgentType agentType) => throw new NotSupportedException();

        public bool TryLocate(int agentType, NavigationPlace place, out NavigationPlace ground) => throw new NotSupportedException();

        public bool CanStand(int agentType, NavigationPlace place, float radius) => throw new NotSupportedException();

        public bool CanReach(int agentType, NavigationPlace start, NavigationPlace goal, float range) => throw new NotSupportedException();

        public PathResult FindPath(in PathRequest request, List<NavigationPlace> corners) => throw new NotSupportedException();

        public bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners) => throw new NotSupportedException();

        public void AddHeights(int agentType, List<NavigationPlace> corners) =>
            throw new NotSupportedException();

        public int FindEdges(int agentType, NavigationPlace place, float radius, Span<GroundEdge> edges) => throw new NotSupportedException();

        public bool SetObstacle(ulong key, in NavigationObstacle obstacle) => throw new NotSupportedException();

        public bool RemoveObstacle(ulong key) => throw new NotSupportedException();

        public void SetClosed(ulong key, bool closed) => throw new NotSupportedException();

        private static void Limit(float from, float way, float min, float max, ref float share)
        {
            if (from + way > max)
            {
                share = Math.Min(share, (max - from) / way);
            }
            else if (from + way < min)
            {
                share = Math.Min(share, (min - from) / way);
            }
        }
    }
}
