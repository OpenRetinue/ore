// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ore.Navigation.Contract;

/// <summary>
/// What every navigator has to do. To run the tests against one, derive a test class from this and build the navigator
/// from the level. Lines and corners may differ between navigators, so none are compared.
/// </summary>
public abstract class NavigatorContractTests
{
    private const float HeightTolerance = 0.5f;

    // How far a border may lie from its true place.
    private const float BorderTolerance = 0.35f;

    private const float AgentRadius = 0.4f;

    // In milliseconds, for questions that a navigator might never answer.
    private const int TimeLimit = 10_000;

    private static readonly Vector3 SouthRoom = new(5, 0, 11);
    private static readonly Vector3 NorthRoom = new(5, 0, 25);
    private static readonly Vector3 Doorway = new(15, 0, 15);
    private static readonly Vector3 Pedestal = new(24, 1.5f, 24);
    private static readonly Vector3 LawnCenter = new(33, 0, 23);
    private static readonly Vector3 Island = new(43, 0, 3);
    private static readonly Vector3 Nowhere = new(-20, 0, -20);
    private static readonly Vector3 OnBridge = new(8, NavigationTestLevel.BridgeHeight, 7);
    private static readonly Vector3 UnderBridge = new(8, 0, 7);

    private INavigator _navigator = null!;
    private int _walker;

    /// <summary>Builds a navigator for walkers of radius 0.4 m and height 1.8 m.</summary>
    protected abstract INavigator CreateNavigator(NavigationTestLevel level);

    [TestInitialize]
    public void BuildNavigator()
    {
        _navigator = CreateNavigator(new NavigationTestLevel());
        _walker = AddAgentType(NavigationTestLevel.Floor, NavigationTestLevel.Floor);
    }

    [TestMethod]
    public void PathLeadsThroughTheDoorAndKeepsToGroundThatCanBeStoodOn()
    {
        PathResult result = Find(SouthRoom, [NorthRoom], out List<NavigationPlace> corners);

        Assert.AreEqual(PathStatus.Found, result.Status);
        AssertNear(SouthRoom, corners[0].Position);
        AssertNear(NorthRoom, corners[^1].Position);
        Assert.AreEqual(LengthOf(corners), result.Length, 0.01f);
        AssertCanBeWalked(corners);
    }

    [TestMethod]
    public void ClosedDoorIsSeenByTheNextQuestion()
    {
        long before = _navigator.Revision;
        Find(SouthRoom, [NorthRoom], out List<NavigationPlace> corners);

        _navigator.SetClosed(NavigationTestLevel.Door, true);

        Assert.AreNotEqual(before, _navigator.Revision);
        Assert.IsFalse(_navigator.IsClear(_walker, CollectionsMarshal.AsSpan(corners)));
        Assert.IsFalse(_navigator.CanStand(_walker, new(Doorway), 0));
        Assert.IsFalse(_navigator.CanReach(_walker, new(SouthRoom), new(NorthRoom), 0));
        Assert.AreEqual(PathStatus.NoWay, Find(SouthRoom, [NorthRoom], out corners).Status);
        Assert.IsEmpty(corners);
    }

    [TestMethod]
    public void OpenedGroundIsUsedAndDoesNotChangeTheRevision()
    {
        _navigator.SetClosed(NavigationTestLevel.Door, true);
        _navigator.SetObstacle(1, new(new(15, 1, 18), new(40, 2, 0.5f), 0));
        long closed = _navigator.Revision;

        _navigator.SetClosed(NavigationTestLevel.Door, false);
        Assert.IsTrue(_navigator.RemoveObstacle(1));

        Assert.IsFalse(_navigator.RemoveObstacle(1));
        Assert.AreEqual(PathStatus.Found, Find(SouthRoom, [NorthRoom], out _).Status);
        Assert.AreEqual(closed, _navigator.Revision);
    }

    [TestMethod]
    public void PathJustReturnedIsClear()
    {
        Random random = new(1);
        for (int i = 0; i < 12; i++)
        {
            Vector3 center = new(3 + (random.NextSingle() * 24), 1, 18 + (random.NextSingle() * 10));
            _navigator.SetObstacle((ulong)i, new(center, new(2, 2, 0.5f), random.NextSingle() * MathF.PI));
        }
        int found = 0;
        for (int i = 0; i < 300; i++)
        {
            Vector3 start = RandomPlace(random);
            Vector3 goal = RandomPlace(random);
            if (Find(start, [goal], out List<NavigationPlace> corners).Status == PathStatus.Found)
            {
                found++;
                Assert.IsTrue(
                    _navigator.IsClear(_walker, CollectionsMarshal.AsSpan(corners)), $"from {start} to {goal}");
            }
        }

        Assert.IsGreaterThan(200, found);
    }

    // Along walls, where a path has many places on one line.
    [TestMethod]
    public void PathDoesNotTurnBackOnItself()
    {
        Random random = new(12);
        for (int box = 0; box < 12; box++)
        {
            _navigator.SetObstacle((ulong)box, new(RandomPlace(random), new(4, 2, 0.5f), random.NextSingle() * 3));
        }
        for (int i = 0; i < 100; i++)
        {
            Vector3 goal = RandomPlace(random);
            Find(RandomPlace(random), [goal], out List<NavigationPlace> corners);
            for (int corner = 1; corner < corners.Count; corner++)
            {
                for (float share = 0; share < 1; share += 0.02f)
                {
                    var start = Vector3.Lerp(corners[corner - 1].Position, corners[corner].Position, share);
                    Find(start, [goal], out List<NavigationPlace> rest);
                    for (int next = 2; next < rest.Count; next++)
                    {
                        Vector3 way = rest[next - 1].Position - rest[next - 2].Position;
                        Vector3 wayOn = rest[next].Position - rest[next - 1].Position;
                        float straightBack = -way.Length() * wayOn.Length();
                        Assert.IsGreaterThan(
                            (0.99f * straightBack) - 1e-3f, Vector3.Dot(way, wayOn), $"from {start} to {goal}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void FloorsAboveEachOtherAreToldApart()
    {
        Assert.IsTrue(_navigator.TryLocate(_walker, new(OnBridge), out NavigationPlace above));
        Assert.IsTrue(_navigator.TryLocate(_walker, new(UnderBridge), out NavigationPlace below));
        PathResult result = Find(UnderBridge, [OnBridge], out List<NavigationPlace> corners);

        Assert.AreEqual(NavigationTestLevel.BridgeHeight, above.Position.Y, HeightTolerance);
        Assert.AreEqual(0, below.Position.Y, HeightTolerance);
        Assert.AreEqual(PathStatus.Found, result.Status);
        Assert.IsGreaterThan(36, result.Length, "the way leads around by the ramp");
        AssertCanBeWalked(corners);
        Assert.IsGreaterThan(
            18, Find(UnderBridge, [OnBridge], out _, range: 2.2f).Length, "the height counts for the range");
    }

    [TestMethod]
    public void FailuresAreToldApart()
    {
        Assert.AreEqual(PathStatus.NoGroundAtStart, Find(Nowhere, [NorthRoom], out _).Status);
        Assert.AreEqual(PathStatus.NoGroundAtGoal, Find(SouthRoom, [Nowhere], out _).Status);
        Assert.AreEqual(PathStatus.NoWay, Find(SouthRoom, [Island], out _).Status);
        Assert.AreEqual(PathStatus.NoWay, Find(SouthRoom, [Nowhere, Island, Nowhere], out _).Status);
        Assert.IsFalse(_navigator.CanReach(_walker, new(SouthRoom), new(Island), 0));
        Assert.IsFalse(_navigator.TryLocate(_walker, new(Nowhere), out _));
    }

    [TestMethod]
    public void NearestReachablePlaceIsTheOneNearestToAnyGoalOrToTheFirst()
    {
        Vector3 farOutside = new(-9, 0, 5);

        PathResult any = Find(
            SouthRoom, [farOutside, new(33, 0, 5)], out List<NavigationPlace> corners, allowNearestReachable: true);
        PathResult first = Find(
            SouthRoom,
            [farOutside, new(33, 0, 5)],
            out List<NavigationPlace> firstCorners,
            GoalChoice.FirstInOrder,
            allowNearestReachable: true);

        Assert.AreEqual(PathStatus.NearestReachable, any.Status);
        Assert.AreEqual(1, any.Goal);
        AssertNear(new(30 - AgentRadius, 0, 5), corners[^1].Position);
        Assert.AreEqual(PathStatus.NearestReachable, first.Status);
        Assert.AreEqual(0, first.Goal);
        AssertNear(new(AgentRadius, 0, 5), firstCorners[^1].Position);
    }

    [TestMethod]
    public void ThePlaceNearestToAPointThatCannotBeReachedIsFoundWithinALimit()
    {
        Vector3 farBank = new(33, 0, 5);

        Assert.IsTrue(_navigator.TryFindNearestReachable(_walker, new(SouthRoom), new(farBank), 10, out NavigationPlace bank));
        Assert.IsTrue(_navigator.TryFindNearestReachable(_walker, new(SouthRoom), new(Pedestal), 5, out NavigationPlace foot));
        Assert.IsTrue(_navigator.TryFindNearestReachable(_walker, new(SouthRoom), new(NorthRoom), 0.5f, out NavigationPlace itself));

        AssertNear(new(30 - AgentRadius, 0, 5), bank.Position);
        Assert.AreEqual(PathStatus.Found, Find(SouthRoom, [foot.Position], out _).Status);
        AssertNear(NorthRoom, itself.Position);
        Assert.IsFalse(_navigator.TryFindNearestReachable(_walker, new(SouthRoom), new(farBank), 3, out _), "it is farther than that");
        _navigator.SetObstacle(1, new(SouthRoom, new(2, 2, 2), 0));
        Assert.IsTrue(_navigator.TryFindNearestReachable(_walker, new(SouthRoom), new(farBank), 10, out bank));
        Assert.AreEqual(PathStatus.Found, Find(SouthRoom, [bank.Position], out _).Status, "also for a walker who stands in an obstacle");
        Assert.IsFalse(_navigator.TryFindNearestReachable(_walker, new(Nowhere), new(NorthRoom), 100, out _), "the walker has no ground");
    }

    [TestMethod]
    public void TheNearestGroundToAPointInTheAirIsOnItsOwnFloor()
    {
        Vector3 onCrate = NorthRoom + new Vector3(0, 1.6f, 0);
        _navigator.SetObstacle(1, new(NorthRoom, new(1, 3.2f, 1), 0));

        Assert.IsTrue(_navigator.TryFindNearestGround(_walker, new(onCrate), 3, out NavigationPlace beside));
        Assert.IsTrue(_navigator.CanStand(_walker, beside, 0));
        Assert.AreEqual(NorthRoom.Y, beside.Position.Y, HeightTolerance);
        Assert.IsLessThan(1.5f, Vector3.Distance(beside.Position, NorthRoom));
        Assert.IsFalse(_navigator.TryFindNearestGround(_walker, new(onCrate), 1.5f, out _), "the height counts too");

        Vector3 belowBridge = OnBridge - new Vector3(0, 1.2f, 0);
        Assert.IsTrue(_navigator.TryFindNearestGround(_walker, new(belowBridge), 5, out NavigationPlace ground));
        AssertNear(UnderBridge, ground.Position);
    }

    [TestMethod]
    public void TheGroundBelowAPointIsTheHighestUnderIt()
    {
        Vector3 aboveBridge = OnBridge + new Vector3(0, 5, 0);

        Assert.IsTrue(_navigator.TryFindGroundBelow(_walker, new(aboveBridge), 10, out NavigationPlace bridge));
        AssertNear(OnBridge, bridge.Position);
        Assert.IsTrue(_navigator.TryFindGroundBelow(_walker, new(OnBridge - new Vector3(0, 1.2f, 0)), 10, out NavigationPlace under));
        AssertNear(UnderBridge, under.Position);
        Assert.IsFalse(_navigator.TryFindGroundBelow(_walker, new(aboveBridge), 4, out _), "it is deeper");
        Assert.IsFalse(_navigator.TryFindGroundBelow(_walker, new(Nowhere + new Vector3(0, 5, 0)), 10, out _));
    }

    [TestMethod]
    public void PathEndsWhereItFirstComesWithinRange()
    {
        PathResult result = Find(SouthRoom, [NorthRoom], out List<NavigationPlace> corners, range: 4);

        Assert.AreEqual(PathStatus.Found, result.Status);
        Assert.IsTrue(_navigator.TryLocate(_walker, new(NorthRoom), out NavigationPlace goal));
        Assert.AreEqual(4, Vector3.Distance(goal.Position, corners[^1].Position), 0.05f);
        Assert.AreEqual(LengthOf(corners), result.Length, 0.01f);
    }

    [TestMethod]
    public void RaisedGoalIsReachedWithARange()
    {
        Vector3 start = new(20, 0, 20);

        Assert.AreEqual(PathStatus.NoGroundAtGoal, Find(start, [Pedestal], out _).Status);
        Assert.AreEqual(PathStatus.Found, Find(start, [Pedestal], out List<NavigationPlace> corners, range: 2.5f).Status);
        Assert.IsLessThanOrEqualTo(2.51f, Vector3.Distance(Pedestal, corners[^1].Position));
        Assert.IsTrue(_navigator.CanReach(_walker, new(start), new(Pedestal), 2.5f));
        Assert.IsFalse(_navigator.CanReach(_walker, new(start), new(Pedestal), 0));
    }

    [TestMethod]
    public void TooLongPathIsAnsweredWithItsFirstPart()
    {
        PathResult whole = Find(SouthRoom, [NorthRoom], out _);

        PathResult result = Find(SouthRoom, [NorthRoom], out List<NavigationPlace> corners, maxLength: 12);

        Assert.AreEqual(PathStatus.TooLong, result.Status);
        Assert.AreEqual(whole.Length, result.Length, 0.01f);
        Assert.AreEqual(12, LengthOf(corners), 0.01f);
        AssertCanBeWalked(corners);
        Assert.AreEqual(
            PathStatus.TooLong, Find(SouthRoom, [Nowhere, NorthRoom, Island], out _, maxLength: 12).Status);
        Assert.AreEqual(PathStatus.TooLong, Find(SouthRoom, [Island], out corners, maxLength: 2, allowNearestReachable: true).Status);
        Assert.AreEqual(2, LengthOf(corners), 0.01f);
    }

    [TestMethod]
    public void GoalIsChosenByWalkOrByOrder()
    {
        // The second lies closer, but behind the wall.
        Vector3 start = new(5, 0, 14);
        Vector3 behindWall = new(5, 0, 16.5f);
        Vector3 sameRoom = new(5, 0, 8);

        Assert.AreEqual(2, Find(start, [Island, behindWall, sameRoom], out List<NavigationPlace> corners).Goal);
        AssertNear(sameRoom, corners[^1].Position);
        Assert.AreEqual(
            1, Find(start, [Island, behindWall, sameRoom], out corners, GoalChoice.FirstInOrder).Goal);
        AssertNear(behindWall, corners[^1].Position);
        Assert.AreEqual(PathStatus.Found, Find(start, [sameRoom, Island], out _).Status);
        PathResult limited = Find(
            start, [Island, behindWall, sameRoom], out corners, GoalChoice.FirstInOrder, maxLength: 10);
        Assert.AreEqual(new(PathStatus.Found, 2, limited.Length, limited.Length), limited, "one within the longest length goes first");
        AssertNear(sameRoom, corners[^1].Position);
    }

    [TestMethod]
    public void ShortestWalkIsNoLongerThanTheWalkToAnyOneGoal()
    {
        const float Range = 3;
        Random random = new(1);
        for (int i = 0; i < 500; i++)
        {
            Vector3 start = RandomPlace(random);
            Vector3[] goals =
            [
                RandomPlace(random),
                Pedestal + new Vector3(random.NextSingle() - 0.5f, 0, random.NextSingle() - 0.5f),
                RandomPlace(random) with { Z = 15 },
            ];

            float shortest = goals
                .Select(goal => Find(start, [goal], out _, range: Range))
                .Where(result => result.Status == PathStatus.Found)
                .Select(result => result.Length)
                .DefaultIfEmpty()
                .Min();

            Assert.AreEqual(shortest, Find(start, goals, out _, range: Range).Length, 0.01f, $"from {start}");
        }
    }

    [TestMethod]
    [Timeout(TimeLimit)]
    [DataRow(1e4f)]
    [DataRow(1e7f)]
    [DataRow(1e12f)]
    [DataRow(1e30f)]
    public void PlaceFarOutsideHasNoGround(float distance)
    {
        NavigationPlace near = new(SouthRoom);
        NavigationPlace far = new(new(distance, 0, 5));

        Assert.IsFalse(_navigator.TryLocate(_walker, far, out _));
        Assert.IsFalse(_navigator.CanStand(_walker, far, 1));
        Assert.IsFalse(_navigator.CanReach(_walker, near, far, 1));
        Assert.IsFalse(_navigator.CanReach(_walker, far, near, 1));
        Assert.IsFalse(_navigator.IsClear(_walker, [near, far]));
        Assert.AreEqual(0, _navigator.FindEdges(_walker, far, 1, new GroundEdge[4]));
        Assert.AreEqual(far.Position, _navigator.MoveAlong(_walker, far, SouthRoom).Position);
        AssertNear(
            new(30 - AgentRadius, 0, 11), _navigator.MoveAlong(_walker, near, new(distance, 0, 11)).Position);
        Assert.AreEqual(PathStatus.NoGroundAtStart, Find(far.Position, [SouthRoom], out _).Status);
        Assert.AreEqual(PathStatus.NoGroundAtGoal, Find(SouthRoom, [far.Position], out _).Status);
        PathResult nearest = Find(
            SouthRoom, [far.Position], out List<NavigationPlace> corners, allowNearestReachable: true);
        Assert.AreEqual(PathStatus.NearestReachable, nearest.Status);
        Assert.IsGreaterThan(30 - AgentRadius - BorderTolerance, corners[^1].Position.X);
    }

    [TestMethod]
    [Timeout(TimeLimit)]
    [DataRow(float.NaN)]
    [DataRow(float.PositiveInfinity)]
    [DataRow(float.NegativeInfinity)]
    public void PositionThatIsNotFiniteIsRefused(float value)
    {
        NavigationPlace near = new(SouthRoom);
        NavigationPlace odd = new(new(5, 0, value));

        Assert.Throws<ArgumentException>(() => _navigator.TryLocate(_walker, odd, out _));
        Assert.Throws<ArgumentException>(() => _navigator.CanStand(_walker, odd, 0));
        Assert.Throws<ArgumentException>(() => _navigator.CanReach(_walker, odd, near, 0));
        Assert.Throws<ArgumentException>(() => _navigator.CanReach(_walker, near, odd, 0));
        Assert.Throws<ArgumentException>(() => _navigator.IsClear(_walker, [near, odd]));
        Assert.Throws<ArgumentException>(() => _navigator.FindEdges(_walker, odd, 1, new GroundEdge[4]));
        Assert.Throws<ArgumentException>(() => _navigator.MoveAlong(_walker, odd, SouthRoom));
        Assert.Throws<ArgumentException>(() => _navigator.MoveAlong(_walker, near, odd.Position));
        Assert.Throws<ArgumentException>(() => Find(odd.Position, [NorthRoom], out _));
        Assert.Throws<ArgumentException>(
            () => Find(SouthRoom, [NorthRoom, odd.Position], out _, allowNearestReachable: true));
        Assert.Throws<ArgumentException>(
            () => _navigator.SetObstacle(1, new(odd.Position, Vector3.One, 0)));
    }

    [TestMethod]
    public void TurnedBoxClosesItsGroundUntilEveryBoxOnItIsRemoved()
    {
        NavigationObstacle box = new(new(15, 1, 22), new(6, 2, 1), MathF.PI / 4);
        Vector3 alongTheBox = new(16.5f, 0, 20.5f);
        Vector3 acrossTheBox = new(16.5f, 0, 23.5f);

        _navigator.SetObstacle(1, box);
        _navigator.SetObstacle(2, box);

        Assert.IsFalse(_navigator.CanStand(_walker, new(alongTheBox), 0));
        Assert.IsTrue(_navigator.CanStand(_walker, new(acrossTheBox), 0));
        _navigator.RemoveObstacle(1);
        Assert.IsFalse(_navigator.CanStand(_walker, new(alongTheBox), 0));
        _navigator.SetObstacle(2, box with { Center = new(15, 1, 27) });
        Assert.IsTrue(_navigator.CanStand(_walker, new(alongTheBox), 0));
        Assert.IsFalse(_navigator.CanStand(_walker, new(new(16.5f, 0, 25.5f)), 0));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WalkerCaughtOnClosedGroundFindsAWayOut(bool isDoor)
    {
        Vector3 caught = isDoor ? Doorway : new(10, 0, 22);
        if (isDoor)
        {
            _navigator.SetClosed(NavigationTestLevel.Door, true);
        }
        else
        {
            _navigator.SetObstacle(1, new(caught + Vector3.UnitY, new(2, 2, 2), 0.3f));
        }

        Assert.IsFalse(_navigator.CanStand(_walker, new(caught), 0));
        Assert.IsTrue(_navigator.TryLocate(_walker, new(caught), out NavigationPlace ground));
        Assert.IsLessThan(BorderTolerance, Vector3.Distance(caught, ground.Position));
        Assert.AreEqual(PathStatus.Found, Find(caught, [NorthRoom], out List<NavigationPlace> corners).Status);
        Assert.IsTrue(_navigator.IsClear(_walker, CollectionsMarshal.AsSpan(corners)));
        NavigationPlace place = new(caught);
        foreach (NavigationPlace corner in corners)
        {
            for (int i = 0; i < 200; i++)
            {
                Vector3 left = corner.Position - place.Position;
                place = _navigator.MoveAlong(
                    _walker, place, place.Position + (left * Math.Min(1, 0.1f / Math.Max(0.001f, left.Length()))));
            }
        }
        AssertNear(NorthRoom, place.Position);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WayOutOfClosedGroundLeadsThroughNoOtherObstacle(bool isInABox)
    {
        Vector3 beside = Doorway with { Z = 14.5f };
        _navigator.SetClosed(NavigationTestLevel.Door, true);
        if (isInABox)
        {
            _navigator.SetObstacle(1, new(beside + Vector3.UnitY, new(0.4f, 2, 0.4f), 0.3f));
        }

        Assert.IsFalse(_navigator.CanStand(_walker, new(beside), 0));
        NavigationPlace stopped = _navigator.MoveAlong(_walker, new(beside), NorthRoom with { X = beside.X });
        Assert.IsLessThanOrEqualTo(14.8f, stopped.Position.Z);
        Assert.IsLessThanOrEqualTo(14.8f, _navigator.MoveAlong(_walker, stopped, NorthRoom with { X = beside.X }).Position.Z);
        Assert.AreEqual(PathStatus.NoWay, Find(beside, [NorthRoom], out _).Status);
        AssertNear(beside with { Z = 12 }, _navigator.MoveAlong(_walker, new(beside), beside with { Z = 12 }).Position);
    }

    [TestMethod]
    public void WalkerBesideAnObstacleWalksAroundIt()
    {
        NavigationObstacle box = new(new(8, 1, 22), new(5, 2, 0.2f), 0.2f);
        Vector3 beside = new(8, 0, 21.6f);
        Vector3 behind = new(8, 0, 25);
        _navigator.SetObstacle(1, box);

        Assert.IsFalse(_navigator.CanStand(_walker, new(beside), 0));
        Assert.IsFalse(_navigator.IsClear(_walker, [new(beside), new(behind)]));
        PathResult result = Find(beside, [behind], out List<NavigationPlace> corners);
        Assert.AreEqual(PathStatus.Found, result.Status);
        Assert.IsGreaterThan(5, result.Length);
        Assert.IsTrue(_navigator.IsClear(_walker, CollectionsMarshal.AsSpan(corners)));
        AssertNear(beside, corners[0].Position);
        NavigationPlace place = corners[0];
        foreach (NavigationPlace corner in corners)
        {
            place = _navigator.MoveAlong(_walker, place, corner.Position);
        }
        AssertNear(behind, place.Position);
    }

    [TestMethod]
    public void WholeDiscHasToBeFree()
    {
        Vector3 nearWall = new(5, 0, 13.6f);

        Assert.IsTrue(_navigator.CanStand(_walker, new(nearWall), 0));
        Assert.IsTrue(_navigator.CanStand(_walker, new(nearWall), 0.8f));
        Assert.IsFalse(_navigator.CanStand(_walker, new(nearWall), 1.6f));
        Assert.IsFalse(_navigator.CanStand(_walker, new(new Vector3(5, 0, 15)), 0));
        Assert.IsFalse(_navigator.CanStand(_walker, new(Nowhere), 0));
    }

    [TestMethod]
    public void StraightWalkEndsAtTheFirstBorder()
    {
        NavigationPlace free = _navigator.MoveAlong(_walker, new(SouthRoom), new(9, 0, 12));
        NavigationPlace stopped = _navigator.MoveAlong(_walker, new(SouthRoom), NorthRoom);
        NavigationPlace uphill = _navigator.MoveAlong(_walker, new(new(28.5f, 0, 7)), OnBridge);

        // Towards a wall at a narrow angle, it must not slide along.
        NavigationPlace grazing = _navigator.MoveAlong(_walker, new(new(2, 0, 14)), new(12, 0, 16));
        Assert.IsLessThan(6, grazing.Position.X);
        AssertNear(new(9, 0, 12), free.Position);
        AssertNear(new(5, 0, 14.8f - AgentRadius), stopped.Position);
        AssertNear(OnBridge, uphill.Position);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(TimeLimit)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void EveryStepOfAWalkIsAnswered(int seed)
    {
        Random random = new(seed);
        for (int walk = 0; walk < 250; walk++)
        {
            NavigationPlace place = new(RandomPlace(random));
            (float z, float x) = MathF.SinCos(random.NextSingle() * MathF.Tau);
            Vector3 step = new Vector3(x, 0, z) * (0.02f + (random.NextSingle() * 0.5f));
            for (int i = 0; i < 100; i++)
            {
                NavigationPlace target = new(place.Position + step);
                _navigator.IsClear(_walker, [place, target]);
                place = _navigator.MoveAlong(_walker, place, target.Position);
            }
        }
    }

    [TestMethod]
    [Timeout(TimeLimit)]
    [DataRow(0.001f)]
    [DataRow(0.005f)]
    [DataRow(0.02f)]
    [DataRow(0.1f)]
    [DataRow(1f)]
    public void ClearWayIsWalkedInStepsOfAnyLength(float step)
    {
        const float Length = 4;
        _navigator.SetObstacle(1, new(new(8, 1, 22), new(5, 2, 0.5f), 0.3f));
        _navigator.SetObstacle(2, new(new(20, 1, 20), new(0.5f, 2, 4), 0.7f));
        Random random = new(1);
        int walks = 0;
        while (walks < (step < 0.01f ? 25 : 100))
        {
            (float z, float x) = MathF.SinCos(random.NextSingle() * MathF.Tau);
            Vector3 way = new(x, 0, z);
            // Where a walk was stopped, the next one starts at a border.
            NavigationPlace place = _navigator.MoveAlong(_walker, new(RandomPlace(random)), RandomPlace(random));
            NavigationPlace end = new(place.Position + (way * Length));
            if (!_navigator.IsClear(_walker, [place, end]))
            {
                continue;
            }
            walks++;
            Vector3 start = place.Position;
            for (int i = 0; i < Length / step; i++)
            {
                place = _navigator.MoveAlong(_walker, place, place.Position + (way * step));
            }
            Assert.IsGreaterThan(
                Length - BorderTolerance, Vector3.Dot(place.Position - start, way), $"from {start} along {way}");
        }
    }

    [TestMethod]
    public void StandingAndCrossingAreSeparatePermissions()
    {
        const uint Both = NavigationTestLevel.Floor | NavigationTestLevel.Lawn;
        int guest = AddAgentType(Both, NavigationTestLevel.Floor);
        int gardener = AddAgentType(Both, Both);
        Assert.AreEqual(guest, AddAgentType(Both, NavigationTestLevel.Floor), "It is known already.");

        Assert.IsFalse(_navigator.CanStand(_walker, new(LawnCenter), 0));
        Assert.IsTrue(_navigator.CanStand(guest, new(LawnCenter), 0));
        Assert.IsFalse(_navigator.CanReach(guest, new(NorthRoom), new(LawnCenter), 0));
        Assert.IsTrue(_navigator.CanReach(guest, new(LawnCenter), new(NorthRoom), 0), "who stands there may leave");
        Assert.IsTrue(_navigator.CanReach(gardener, new(NorthRoom), new(LawnCenter), 0));
    }

    [TestMethod]
    public void WalkerGetsToEveryPointAroundAPlaceThatIsOpen()
    {
        const int Directions = 32;
        Random random = new(5);
        for (int box = 0; box < 60; box++)
        {
            _navigator.SetObstacle((ulong)box, new(RandomPlace(random), new(0.3f, 2, 0.3f), random.NextSingle() * 3));
        }
        int open = 0;
        int partlyClosed = 0;
        for (int i = 0; i < 2000; i++)
        {
            NavigationPlace place = new(RandomPlace(random));
            float radius = 0.3f + (random.NextSingle() * 3);
            int reached = Enumerable.Range(0, Directions).Count(index =>
            {
                (float sin, float cos) = MathF.SinCos(index * MathF.Tau / Directions);
                Vector3 target = place.Position + (radius * new Vector3(sin, 0, cos));
                Vector3 end = _navigator.MoveAlong(_walker, place, target).Position;
                return Vector2.Distance(new(target.X, target.Z), new(end.X, end.Z)) < 1e-3f;
            });
            if (_navigator.IsOpen(_walker, place, radius))
            {
                open++;
                Assert.AreEqual(Directions, reached, $"around {place.Position} within {radius}");
            }
            partlyClosed += reached is > 0 and < Directions ? 1 : 0;
        }

        Assert.IsGreaterThan(100, open);
        Assert.IsGreaterThan(100, partlyClosed);
    }

    [TestMethod]
    public void EdgesLimitTheCentreOfAWalker()
    {
        Span<GroundEdge> edges = new GroundEdge[8];

        int none = _navigator.FindEdges(_walker, new(new(5, 0, 20)), 2, edges);
        int count = _navigator.FindEdges(_walker, new(new(5, 0, 13)), 2, edges);

        Assert.AreEqual(0, none);
        // A navigator that does not know its borders returns none.
        foreach (GroundEdge edge in edges[..count])
        {
            Assert.AreEqual(14.8f - AgentRadius, edge.Start.Z, BorderTolerance);
            Assert.AreEqual(14.8f - AgentRadius, edge.End.Z, BorderTolerance);
        }
    }

    private static Vector3 RandomPlace(Random random) => random.Next(4) == 0
        ? new(7 + (random.NextSingle() * 12), NavigationTestLevel.BridgeHeight, 7)
        : new(1 + (random.NextSingle() * 28), 0, 1 + (random.NextSingle() * 28));

    private static float LengthOf(List<NavigationPlace> corners) =>
        corners.Zip(corners.Skip(1), (start, end) => Vector3.Distance(start.Position, end.Position)).Sum();

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.IsLessThan(
            BorderTolerance, Vector2.Distance(new(expected.X, expected.Z), new(actual.X, actual.Z)), $"{actual}");
        Assert.AreEqual(expected.Y, actual.Y, HeightTolerance, $"{actual}");
    }

    private int AddAgentType(uint standing, uint path) =>
        _navigator.AddAgentType(
            new() { Radius = AgentRadius, Height = 1.8f, StandingLayers = standing, PathLayers = path });

    private PathResult Find(
        Vector3 start,
        Vector3[] goals,
        out List<NavigationPlace> corners,
        GoalChoice goalChoice = GoalChoice.ShortestWalk,
        float range = 0,
        float maxLength = float.PositiveInfinity,
        bool allowNearestReachable = false)
    {
        corners = [];
        PathRequest request = new()
        {
            AgentType = _walker,
            Start = new(start),
            Goals = goals.Select(goal => new NavigationPlace(goal)).ToArray(),
            GoalChoice = goalChoice,
            Range = range,
            MaxLength = maxLength,
            AllowNearestReachable = allowNearestReachable,
        };
        PathResult result = _navigator.FindPath(request, corners);
        for (int asked = 1; result.Status == PathStatus.NotYet && asked < 10_000; asked++)
        {
            result = _navigator.FindPath(request, corners);
        }
        return result;
    }

    // Looks every 10 cm. A path runs along borders, so ground right beside it is enough.
    private void AssertCanBeWalked(List<NavigationPlace> corners)
    {
        Assert.IsTrue(_navigator.IsClear(_walker, CollectionsMarshal.AsSpan(corners)));
        foreach ((NavigationPlace start, NavigationPlace end) in corners.Zip(corners.Skip(1)))
        {
            int steps = (int)(Vector3.Distance(start.Position, end.Position) / 0.1f) + 1;
            for (int i = 0; i <= steps; i++)
            {
                var point = Vector3.Lerp(start.Position, end.Position, (float)i / steps);
                Assert.IsTrue(
                    new[] { Vector3.Zero, new(0.05f, 0, 0), new(-0.05f, 0, 0), new(0, 0, 0.05f), new(0, 0, -0.05f) }
                        .Any(aside => _navigator.CanStand(_walker, new(point + aside), 0)),
                    $"{point}");
            }
        }
    }
}
