// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Movement;

/// <summary>Two platforms that a rule of a game moves between a low and a high landing. Their decks are 6 m by 6 m, with a hole of 2 m in the middle, and stand turned by a quarter at
/// the high one. The first begins at the low one, at 0, and the second at the high one, 20 m aside.</summary>
[TestClass]
public sealed class DeckGroundTests
{
    private const int TicksPerSecond = 20;
    private const int RideSteps = 100;

    private static readonly Vector3 High = new(30, 5, 0);
    private static readonly Vector3 Aside = new(0, 0, 20);
    private static readonly Vector3 Up = Vector3.UnitY;
    private static readonly NavigationMeshSettings Settings = new();
    private static readonly IReadOnlyList<NavigationMesh> Regions = NavigationMesh.BuildRegions(
        new Dictionary<string, NavigationGeometry> { ["low"] = Landing(-14, -3, Vector3.Zero, 0), ["high"] = Landing(33, 44, High, MathF.PI / 2) }, Settings);

    // At a corner of the deck the second has their place in the hole, and the third beyond the edge.
    private static readonly Formation Places = new([new FormationPlace(0, 1.2f), new FormationPlace(2, 1.2f), new FormationPlace(-2, 1.2f)]);

    // Nobody gets past it between the hole and the edge.
    private static readonly Vector3 BoxSize = new(1.6f, 1, 1);

    private readonly RuleSchema _schema;
    private readonly Operation<FaceFormation, FormationFaced> _face;
    private readonly Life _life;
    private World _world;
    private readonly EntityId _first;
    private readonly EntityId _second;
    private int _step;
    private int _walksBegun;
    private int _stepsWithoutGround;
    private bool _isMovedByRule;

    public DeckGroundTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Full());
        rules.AddVolumes(new VolumeOptions());
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 1,
                BlockedSeconds = 1,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        _face = rules.AddFormations(new FormationOptions());
        rules.AddRule("opens", 1, new OpensRule());
        rules.AddRule("closes", 1, new ClosesRule());
        rules.AddRule("counts", 1, new CountsRule(this));
        rules.AddRule("moves", 1, new MovesRule(this));
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: MakeNavigator(Regions), avoidance: new DotRecastAvoidance(1f / TicksPerSecond)) { ThrowsOnRuleError = true };
        _first = CreatePlatform(Vector3.Zero, facing: 0);
        _second = CreatePlatform(High + Aside, facing: MathF.PI / 2);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void WhoeverRidesFindsTheGroundOfTheirOwnDeckAndNoOther(bool isLoaded)
    {
        EntityId one = CreateOn(_first, new(2, 0, 0.5f));
        EntityId other = CreateOn(_second, new(-2, 0, -0.5f));
        EntityId bystander = CreateBody(new(-8, 0, 0));
        _world.Step();
        Assert.IsTrue(_world.View.CanWalkTo(one, bystander, 0.1f));

        while (_step < RideSteps - 1)
        {
            Ride(isLoaded);
            foreach ((EntityId rider, EntityId platform) in new[] { (one, _first), (other, _second) })
            {
                Vector3 own = OffsetOf(rider, platform);
                Assert.IsTrue(CanWalkTo(rider, platform, own with { X = -own.X }), "around the hole");
                Assert.IsFalse(CanWalkTo(rider, platform, Vector3.Zero), "the hole");
                Assert.IsFalse(CanWalkTo(rider, platform, new(5, 0, 0)), "beyond the edge");
                Assert.IsFalse(_world.View.CanWalkTo(rider, bystander, 0.1f));
                Assert.IsFalse(_world.View.CanWalkTo(bystander, rider, 0.1f));
                Assert.IsTrue(_world.View.TryFindNearestReachable(rider, new(At(platform, new(0, 0, 0.5f))), 2, out NavigationPlace found));
                Assert.AreEqual(1.5f, _world.View.Keep(found, platform).Place.Position.Z, 0.15f, "beside the hole");
                Vector3 reached = _world.View.Keep(_world.View.MoveAlong(rider, At(platform, own * 3)), platform).Place.Position;
                Assert.AreEqual(2.5f, MathF.Abs(reached.X), 0.15f, "the edge");
            }
            Assert.IsFalse(_world.View.CanWalkTo(one, other, 1));
            Assert.IsTrue(_world.View.CanWalkTo(bystander, new NavigationPlace(new(-5, 0, 3)), 0.1f));
        }
        Assert.AreEqual(default, new KeptPlace(_world.View.GetPlace(one)).Platform, "a place of the world");
        Ride(isLoaded);

        Assert.IsNull(_world.View.GetPlace(one).Region);
        Assert.IsTrue(_world.View.CanWalkTo(one, new NavigationPlace(High + new Vector3(8, 0, 0)), 0.1f));
        Assert.IsTrue(_world.View.CanWalkTo(other, bystander, 0.1f));
    }

    [TestMethod]
    public void AfterALoadOnTheWayTheOtherStopWillDoForTheGroundOfTheDeck()
    {
        EntityId rider = CreateOn(_first, new(2, 0, 0.5f));
        _world.Step();
        Ride();
        DotRecastNavigator navigator = MakeNavigator([]);

        Load(navigator);
        Ride();
        Assert.IsFalse(CanWalkTo(rider, _first, new(-2, 0, 0.5f)), "no stop is there");
        _world.ChangeGround(() => navigator.Add(Regions.Single(static region => region.Region == "high")));

        Assert.IsTrue(CanWalkTo(rider, _first, new(-2, 0, 0.5f)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void AWalkGoesAroundTheHoleWhileThePlatformMovesAndTurns(bool isLoaded)
    {
        EntityId rider = CreateOn(_first, new(2, 0, 2));
        _world.Step();
        Ride(isLoaded);
        EntityId order = Walk(rider, _first, new(-2, 0, -2));

        float meters = 0;
        while (_world.Exists(order))
        {
            Vector3 before = OffsetOf(rider, _first);
            Ride(isLoaded);
            Vector3 offset = OffsetOf(rider, _first);
            meters += GroundRunner.LengthAlongGround(offset - before);
            Assert.IsLessThan(RideSteps, _step, "It is there before the platform is.");
            Assert.IsLessThan(3.01f / TicksPerSecond, GroundRunner.LengthAlongGround(offset - before));
            Assert.IsGreaterThan(1.3f, Math.Max(MathF.Abs(offset.X), MathF.Abs(offset.Z)), "beside the hole");
            Assert.AreEqual(0, offset.Y, 0.1f);
            Assert.IsTrue(!_world.View.TryGetWalk(rider, out CurrentWalk walk) || walk is { WaitsFor: WalkWait.Nothing, Goal: not null });
        }

        AssertNear(new(-2, 0, -2), rider, _first);
        Assert.IsInRange(5.6f, 7.5f, meters);
    }

    [TestMethod]
    public void AWalkOffTheDeckWaitsForTheArrival()
    {
        EntityId rider = CreateOn(_first, new(2, 0, 0.5f));
        _world.Step();
        Ride();
        Vector3 landing = High + new Vector3(8, 0, 3);
        EntityId order = _world.Attach(rider, new MoveTo(new Walk(new NavigationPlace(landing), 3)));

        while (_step < RideSteps - 1)
        {
            Ride();
            AssertNear(new(2, 0, 0.5f), rider, _first, within: 1e-3f);
            Assert.IsTrue(_world.View.TryGetWalk(rider, out CurrentWalk walk));
            Assert.AreEqual(WalkWait.Ride, walk.WaitsFor);
        }
        Ride();
        Step(4 * TicksPerSecond);

        Assert.IsFalse(_world.Exists(order));
        Assert.AreEqual(0, Vector3.Distance(landing, _world.View.GetPlace(rider).Position), 0.1f);
    }

    [TestMethod]
    public void AWalkToWhereTheDeckHasNoGroundWaitsForTheArrival()
    {
        EntityId rider = CreateOn(_first, new(2, 0, 2));
        _world.Step();
        Step(RideSteps - 2, rides: true);
        Vector3 edge = new(0, 0, 2.9f);
        EntityId order = Walk(rider, _first, edge);

        Ride();
        Assert.IsTrue(_world.View.TryGetWalk(rider, out CurrentWalk walk));
        Assert.AreEqual(WalkWait.Ride, walk.WaitsFor);
        Ride();
        Step(3 * TicksPerSecond);

        Assert.IsFalse(_world.Exists(order));
        AssertNear(edge, rider, _first);
    }

    [TestMethod]
    public void OfSeveralGoalsAWalkTakesTheOneWithTheShortestWayOnTheDeck()
    {
        EntityId rider = CreateOn(_first, new(2, 0, 0.5f));
        _world.Step();
        Ride();
        Vector3 beside = At(_first, new(4, 0, 0.5f));
        Vector3 beyondTheHole = At(_first, new(-1.5f, 0, 0.5f));
        Vector3 nearest = new(-0.2f, 0, -2.4f);
        _world.Attach(rider, new MoveTo(new Walk([new(beside), new(beyondTheHole), new(At(_first, nearest))], 3)));

        Step(2 * TicksPerSecond, rides: true);

        AssertNear(nearest, rider, _first);
    }

    [TestMethod]
    [DataRow(1.5f)]
    [DataRow(3)]
    public void AWalkWithARangeComesNearTheGoalOnTheDeckAndNotTheOneBeyondItsEdge(float range)
    {
        EntityId rider = CreateOn(_first, new(-2, 0, 0.5f));
        _world.Step();
        Vector3 offset = new(2.4f, 0, 0.5f);
        EntityId order = _world.Attach(rider, new MoveTo(new Walk([new(At(_first, new(-3.6f, 0, 0.5f))), new(At(_first, offset))], 3, range)));

        Step(3 * TicksPerSecond, rides: true);

        Assert.IsFalse(_world.Exists(order));
        AssertNear(offset, rider, _first, within: range + 0.1f);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void AWalkRemembersItsOtherGoalsUntilTheArrival(bool isLoaded)
    {
        EntityId rider = CreateOn(_first, new(1, 0, 2.4f));
        Vector3 landing = High + new Vector3(4, 0, 1.4f);
        EntityId order = _world.Attach(rider, new MoveTo(new Walk([new(At(_first, new(-2, 0, -2.4f))), new(landing)], 0.5f)));
        _world.Step();
        while (_step < RideSteps - 1)
        {
            Ride(isLoaded);
            Assert.IsTrue(_world.View.TryGetWalk(rider, out CurrentWalk walk));
            Assert.AreEqual(WalkWait.Nothing, walk.WaitsFor);
        }
        Ride(isLoaded);
        Step(7 * TicksPerSecond);

        Assert.IsFalse(_world.Exists(order));
        Assert.AreEqual(0, Vector3.Distance(landing, _world.View.GetPlace(rider).Position), 0.1f);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void WalkersOnTheDeckPassEachOtherAndGoAroundWhoeverStands(bool isLoaded)
    {
        EntityId one = CreateOn(_first, new(2.2f, 0, 2));
        EntityId other = CreateOn(_first, new(-2.2f, 0, 2));
        EntityId third = CreateOn(_first, new(2.2f, 0, -2));
        EntityId standing = CreateOn(_first, new(0, 0, -2.4f));
        _world.Step();
        Ride(isLoaded);
        Walk(one, _first, new(-2.2f, 0, 2));
        Walk(other, _first, new(2.2f, 0, 2));
        Walk(third, _first, new(-2.2f, 0, -2));

        while (_step < RideSteps - 1)
        {
            Ride(isLoaded);
            Assert.IsGreaterThan(0.75f, Vector3.Distance(OffsetOf(one, _first), OffsetOf(other, _first)));
            Assert.IsGreaterThan(0.75f, Vector3.Distance(OffsetOf(third, _first), OffsetOf(standing, _first)));
        }

        AssertNear(new(-2.2f, 0, 2), one, _first);
        AssertNear(new(2.2f, 0, 2), other, _first);
        AssertNear(new(-2.2f, 0, -2), third, _first);
        AssertNear(new(0, 0, -2.4f), standing, _first, within: 1e-3f);
    }

    [TestMethod]
    public void AWalkThatIsSentOffTheDeckWaitsAndGoesOnOnceItIsSentBack()
    {
        EntityId rider = CreateOn(_first, new(2, 0, 2));
        _world.Step();
        Ride();
        Walk(rider, _first, new(-2, 0, -2));
        Step(5, rides: true);
        Assert.IsTrue(_world.View.TryGetWalk(rider, out CurrentWalk walk));

        Send(rider, walk.Walk, High + new Vector3(8, 0, 3));
        Ride();
        Vector3 waits = OffsetOf(rider, _first);
        Step(5, rides: true);
        AssertNear(waits, rider, _first, within: 1e-3f);
        Send(rider, walk.Walk, At(_first, new(2, 0, -2)));
        Step(2 * TicksPerSecond, rides: true);

        AssertNear(new(2, 0, -2), rider, _first);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, true, DisplayName = "A volume, loaded after each step")]
    public void AWayLeadsAroundABoxThatRidesAndThroughItsPlaceOnceItIsGone(bool isVolume, bool isLoaded)
    {
        EntityId rider = CreateOn(_first, new(-2, 0, -2));
        EntityId box = CreateBox(new(-2, 0, 0), facing: 0, isVolume);
        _world.Step();
        Ride(isLoaded);

        Assert.IsGreaterThan(1.3f, FarthestOnTheWayTo(new(-2, 0, 2)), "on the other side of the hole");
        _world.Remove(box);
        Ride(isLoaded);
        Assert.IsLessThan(-1.3f, FarthestOnTheWayTo(new(-2, 0, -2)), "past the hole");
        Assert.IsLessThan(RideSteps, _step);

        float FarthestOnTheWayTo(Vector3 offset)
        {
            EntityId order = Walk(rider, _first, offset, speed: 5);
            float farthest = float.NegativeInfinity;
            while (_world.Exists(order))
            {
                Ride(isLoaded);
                farthest = Math.Max(farthest, OffsetOf(rider, _first).X);
            }
            AssertNear(offset, rider, _first);
            return farthest;
        }
    }

    [TestMethod]
    public void NobodyWalksIntoABoxInTheStepInWhichThePlatformLeaves()
    {
        _world.Attach(_first, new Moves());
        EntityId rider = CreateOn(_first, new(-2, 0, -1.05f));
        CreateBox(new(-2, 0, 0), facing: 0, isVolume: true);
        _world.Step();
        Walk(rider, _first, new(-2, 0, 2), speed: 5);

        _isMovedByRule = true;
        Step(1, rides: true);

        Assert.IsLessThan(-0.9f, OffsetOf(rider, _first).Z);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void ABoxAtRestOnADeckBuildsNoGroundOnTheWay(bool isLoaded)
    {
        EntityId rider = CreateOn(_first, new(-2, 0, -2));
        EntityId[] boxes = [CreateBox(new(-2, 0, 0.1f), facing: 0.3f, isVolume: false), CreateBox(new(1.9f, 0, 0), facing: 0.7f, isVolume: true)];
        _world.Step();
        Ride(isLoaded);
        NavigationObstacle[] closed = BoxesOnDeck();
        (long, long) ground = _world.View.GetRevisionOfGround();

        while (_step < RideSteps - 1)
        {
            Ride(isLoaded);
            Assert.AreSequenceEqual(closed, BoxesOnDeck());
            Assert.IsTrue(isLoaded || ground == _world.View.GetRevisionOfGround(), $"{_step}");
            Assert.IsFalse(CanWalkTo(rider, _first, new(-2, 0, 2)));
        }

        NavigationObstacle[] BoxesOnDeck() => [.. boxes.Select(box => _world.Store.Get(box, _schema.BoxOnDeck))];
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Moved by a rule, after the ground of the stops is compared")]
    public void AWalkOnTheDeckGoesOnAcrossTheDepartureAndTheArrival(bool isMovedByRule)
    {
        if (isMovedByRule)
        {
            _world.Attach(_first, new Moves());
        }
        EntityId rider = CreateOn(_first, new(2, 0, 2));
        _world.Attach(rider, new Counts());
        _world.Step();
        EntityId order = Walk(rider, _first, new(2, 0, -2), speed: 0.7f);
        Step(5);
        float least = OffsetOf(rider, _first).Z;

        for (int step = 0; step < RideSteps; step++)
        {
            _isMovedByRule = isMovedByRule;
            Ride();
            float now = OffsetOf(rider, _first).Z;
            Assert.IsLessThan(least, now, $"{step}");
            least = now;
        }
        _isMovedByRule = false;
        Assert.IsTrue(_world.Exists(order));
        Assert.AreEqual(0, _stepsWithoutGround);
        Step(TicksPerSecond);

        Assert.IsFalse(_world.Exists(order));
        AssertNear(new(2, 0, -2), rider, _first);
        Assert.AreEqual(1, _walksBegun);
    }

    [TestMethod]
    [DataRow(1.5f, true, DisplayName = "Its turn comes on the way, loaded after each step")]
    [DataRow(0.7f, false, DisplayName = "Its turn comes after the arrival")]
    public void AnOrderThatWaitsForItsTurnGoesAlongWithTheDeck(float speed, bool isLoaded)
    {
        EntityId rider = CreateOn(_first, new(2, 0, 2));
        _world.Step();
        EntityId order = Walk(rider, _first, new(2, 0, -2), speed);
        EntityId next = AddStep(rider, new MoveTo(new Walk([new(new(-20, 0, 0)), new(At(_first, new(-2, 0, -2)))], 3)));

        while (_step < RideSteps)
        {
            Ride(isLoaded);
            Vector3 leadsTo = _world.Exists(next) ? _world.View.PreviewStep(next)!.Value.Walk!.Goals[^1].Position : At(_first, new(-2, 0, -2));
            Assert.AreEqual(0, Vector3.Distance(At(_first, new(-2, 0, -2)), leadsTo), 1e-3f);
        }
        Assert.AreEqual(speed < 1, _world.Exists(order));
        Step(3 * TicksPerSecond);

        Assert.IsFalse(_world.Exists(next));
        AssertNear(new(-2, 0, -2), rider, _first);
    }

    [TestMethod]
    public void AnOrderThatWaitsOnTheLandingLeadsOntoTheDeckThatHasArrivedThere()
    {
        EntityId walker = CreateBody(High + new Vector3(8, 0, 0));
        _world.Step();
        Ride();
        _world.Attach(walker, new MoveTo(new Walk(new NavigationPlace(High + new Vector3(10, 0, 0)), 0.35f)));
        _world.Land();
        EntityId next = AddStep(walker, new MoveTo(new Walk(new NavigationPlace(At(_first, new(2, 0, -2))), 3)));

        Step(RideSteps - 1, rides: true);
        Assert.IsTrue(_world.Exists(next));
        Step(6 * TicksPerSecond);

        Assert.IsFalse(_world.Exists(next));
        AssertNear(new(2, 0, -2), walker, _first);
    }

    [TestMethod]
    public void AnOrderGoesOnToItsPlaceOnTheDeckAfterAThrow()
    {
        EntityId rider = CreateOn(_first, new(2, 0, 2));
        _world.Step();
        EntityId order = Walk(rider, _first, new(2, 0, -2));
        Step(10, rides: true);
        _world.Attach(rider, new Fling(direction: 0, distance: 0.5f, seconds: 0.5f));

        Step(2 * TicksPerSecond, rides: true);

        Assert.IsFalse(_world.Exists(order));
        AssertNear(new(2, 0, -2), rider, _first);
    }

    [TestMethod]
    [DataRow(1, 2.5f, DisplayName = "At the edge")]
    [DataRow(-1, 1.5f, DisplayName = "At the hole")]
    public void AThrowEndsWhereTheGroundOfTheDeckDoes(int side, float end)
    {
        EntityId rider = CreateOn(_first, new(2, 0, 0));
        _world.Step();
        Ride();
        Vector3 way = At(_first, new(side, 0, 0)) - At(_first, Vector3.Zero);
        _world.Attach(rider, new Fling(MathF.Atan2(way.X, way.Z), distance: 4, seconds: 0.2f));

        Step(10, rides: true);

        AssertNear(new(end, 0, 0), rider, _first, within: 0.15f);
    }

    [TestMethod]
    public void AnOrderThatEndsBesideItsPlaceOnTheDeckHasArrivedIfThatIsNearEnough()
    {
        Vector3 taken = new(-2, 0, 2);
        CreateOn(_first, taken);
        EntityId rider = CreateOn(_first, new(2, 0, 2));
        _world.Step();
        EntityId order = _world.Attach(rider, new MoveTo(new Walk(new NavigationPlace(At(_first, taken)), 3)) { NearEnough = 1.2f });
        // A step that fails takes those after it along.
        AddStep(rider, new MoveTo(new Walk(new NavigationPlace(At(_first, new(2, 0, -2))), 3)));

        Step(RideSteps - 1, rides: true);

        Assert.IsFalse(_world.Exists(order));
        AssertNear(new(2, 0, -2), rider, _first);
    }

    [TestMethod]
    [DataRow(2.9f, 0.5f)]
    [DataRow(-0.5f, -2.8f)]
    public void WhoeverStandsBesideTheGroundOfTheDeckStaysThereUntilTheyWalk(float x, float z)
    {
        Vector3 edge = new(x, 0, z);
        EntityId rider = CreateOn(_first, edge);
        EntityId neighbor = CreateOn(_first, new(2, 0, 2));
        _world.Step();
        Step(TicksPerSecond, rides: true);
        AssertNear(edge, rider, _first, within: 1e-3f);

        Walk(neighbor, _first, new(-2, 0, 2));
        EntityId order = Walk(rider, _first, new(-2, 0, -2));
        while (_world.Exists(order))
        {
            Vector3 before = OffsetOf(rider, _first);
            Ride();
            Assert.IsLessThan(RideSteps, _step);
            Assert.IsLessThan(3.01f / TicksPerSecond, GroundRunner.LengthAlongGround(OffsetOf(rider, _first) - before), "at walking pace");
        }

        AssertNear(new(-2, 0, -2), rider, _first);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void FollowersFormUpOnTheDeckBehindALeaderWhoWalksThere(bool isLoaded)
    {
        (_, EntityId leader, EntityId[] followers) = CreateParty(new(-2, 0, -2), new(-2, 0, -0.8f), new(-2, 0, 0.4f), new(-2, 0, 1.6f));
        EntityId left = CreateBody(new(-8, 0, 0));
        _world.Attach(left, new Member(GroupOf(leader)));
        Step(1);
        Follow(5, [.. followers, left], isLoaded, rides: true);
        Assert.IsFalse(followers.Any(IsWalking));

        Walk(leader, _first, new(2, 0, 2), speed: 4);
        while (_step < RideSteps - 1)
        {
            Follow(1, [.. followers, left], isLoaded, rides: true);
            Assert.IsFalse(IsWalking(left));
            foreach (Vector3 offset in followers.Select(who => OffsetOf(who, _first)))
            {
                float farthest = Math.Max(MathF.Abs(offset.X), MathF.Abs(offset.Z));
                Assert.IsInRange(1.3f, 2.6f, farthest, "between the hole and the edge");
            }
        }

        AssertNear(new(2, 0, 2), leader, _first);
        Vector3[] stand = [.. followers.Select(who => OffsetOf(who, _first))];
        Assert.IsFalse(followers.Any(IsWalking));
        foreach (EntityId follower in followers)
        {
            Assert.IsTrue(_world.View.TryGetFormationPlace(follower, out NavigationPlace place));
            Assert.AreEqual(0, Vector3.Distance(place.Position, _world.View.GetPlace(follower).Position), 0.5f);
            Assert.IsInRange(0.75f, 4, Vector3.Distance(new(2, 0, 2), OffsetOf(follower, _first)));
        }
        Follow(1, [.. followers, left], isLoaded, rides: true);
        for (int step = 0; step < TicksPerSecond; step++)
        {
            Follow(1, [.. followers, left], isLoaded);
            Assert.IsFalse(followers.Append(left).Any(IsWalking));
        }
        Assert.IsTrue(followers.Zip(stand).All(pair => Vector3.Distance(OffsetOf(pair.First, _first), pair.Second) < 1e-3f));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "The leader stands")]
    [DataRow(true, DisplayName = "The leader walks all the time")]
    public void NeitherADepartureNorAnArrivalLaysAFormationAnewOrBeginsAWalk(bool walks)
    {
        (EntityId group, EntityId leader, EntityId[] followers) = CreateParty(new(-2, 0, -2), new(-2, 0, 0.4f), new(-2, 0, 1.6f), new(0, 0, 2));
        foreach (EntityId follower in followers)
        {
            _world.Attach(follower, new Counts());
        }
        _world.Request(_face, new FaceFormation(group, 0));
        if (walks)
        {
            Walk(leader, _first, new(2, 0, -2), speed: 0.6f);
        }
        Follow(10, followers);
        Assert.IsTrue(followers.Any(IsWalking));
        int begun = _walksBegun;
        Vector3[] laid = PlacesOnDeck();

        Follow(1, followers, rides: true);
        Assert.AreEqual(walks, followers.Any(IsWalking));
        Assert.AreEqual(begun, _walksBegun);
        laid = walks ? laid : [.. followers.Select(who => OffsetOf(who, _first))];
        for (int step = 0; step < RideSteps + 10; step++)
        {
            begun = _walksBegun;
            Follow(1, followers, rides: _step < RideSteps);
            Assert.IsTrue(_walksBegun == begun || (walks && step is > 5 and < RideSteps - 5), $"{step}");
            Assert.IsTrue(PlacesOnDeck().Zip(laid).All(static pair => Vector3.Distance(pair.First, pair.Second) < 0.01f), $"{step}");
        }

        Assert.AreEqual(walks, IsWalking(leader));

        Vector3[] PlacesOnDeck() => [.. followers.Select(who =>
        {
            Assert.IsTrue(_world.View.TryGetFormationPlace(who, out NavigationPlace place));
            return _world.View.Keep(place, _first).Place.Position + Up;
        })];
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void WhoeverWalksToTheirPlaceFinishesThatAsThePlatformLeavesAndTheOthersStay(bool isLoaded)
    {
        (EntityId group, EntityId leader, EntityId[] followers) = CreateParty(new(-2, 0, -2), new(-2, 0, 2), new(2, 0, 2));
        _world.Request(_face, new FaceFormation(group, MathF.PI));
        _world.Step();
        _world.Attach(followers[0], new KeepPlace(3));
        Step(3);
        Assert.IsTrue(_world.View.TryGetFormationPlace(followers[0], out NavigationPlace place));
        Vector3 laid = _world.View.Keep(place, _first).Place.Position + Up;
        Assert.IsGreaterThan(1, Vector3.Distance(laid, OffsetOf(followers[0], _first)));

        // From then on both are sent wherever their place is.
        Step(1, rides: true);
        Follow(RideSteps - 2, followers, isLoaded, rides: true);

        AssertNear(laid, followers[0], _first);
        AssertNear(new(2, 0, 2), followers[1], _first, within: 1e-3f);
        AssertNear(new(-2, 0, -2), leader, _first, within: 1e-3f);
    }

    [TestMethod]
    [DataRow(1, false)]
    [DataRow(1, true, DisplayName = "Loaded after each step")]
    [DataRow(RideSteps - 5, false, DisplayName = "They walk on after the arrival")]
    public void APartyIsSentToAPointOnTheirDeckByItsPositionAlone(int steps, bool isLoaded)
    {
        (_, EntityId leader, EntityId[] followers) = CreateParty(new(-2, 0, -2), new(-2, 0, -0.8f), new(-2, 0, 0.4f), new(-2, 0, 1.6f));
        EntityId left = CreateBody(new(-8, 0, 0));
        _world.Step();
        Step(steps, rides: true);
        Vector3 wanted = new(2, 0, 1.8f);
        FormationWalkOrder order = new(new(At(_first, wanted)), Speed: 3, Places.Places, Within: 0.5f);

        SharedOrderAnswer[] answers = Give([leader, left, .. followers], order);

        Assert.AreEqual("nobody can stand there", answers[1].Refusal?.Reason, "whoever is on the landing");
        Assert.IsTrue(answers.Where((_, index) => index != 1).All(static answer => answer.Refusal is null));
        while (answers.Any(answer => _world.Exists(answer.Started)))
        {
            Assert.IsLessThan(RideSteps + (3 * TicksPerSecond), _step);
            if (_step < RideSteps)
            {
                Ride(isLoaded);
            }
            else
            {
                Step(1);
                _step++;
            }
        }
        EntityId[] party = [leader, .. followers];
        Assert.IsTrue(party.Any(who => Vector3.Distance(OffsetOf(who, _first), wanted) < 0.1f));
        foreach (Vector3 offset in party.Select(who => OffsetOf(who, _first)))
        {
            Assert.IsLessThan(3.5f, Vector3.Distance(offset, wanted));
            Assert.IsInRange(1.3f, 2.7f, Math.Max(MathF.Abs(offset.X), MathF.Abs(offset.Z)), "between the hole and the edge");
        }
    }

    [TestMethod]
    public void WhoeverIsOnTheLandingCanBePutOntoADeckOnItsWay()
    {
        EntityId rider = CreateOn(_first, new(2, 0, 0.5f));
        EntityId left = CreateBody(new(-8, 0, 0));
        _world.Step();
        Ride();
        NavigationPlace deck = new(At(_first, new(-2, 0, 0.5f)));
        NavigationPlace landing = new(new(-8, 0, 3));

        Assert.IsTrue(_world.View.TryFindRoom(rider, deck, 0.5f, out _));
        Assert.IsTrue(_world.View.TryFindRoom(left, deck, 0.5f, out _));
        Assert.IsTrue(_world.View.TryFindRoom(rider, landing, 0.5f, out NavigationPlace found));
        Assert.AreEqual(landing.Position, found.Position);
        _world.PutBodies([new BodyPlacement(rider, found), new BodyPlacement(left, deck)], within: 0.5f);
        Ride();
        Assert.IsFalse(_world.View.TryGetPlatform(rider, out _));
        AssertNear(new(-2, 0, 0.5f), left, _first);
    }

    private SharedOrderAnswer[] Give(EntityId[] who, in FormationWalkOrder order)
    {
        var answers = new SharedOrderAnswer[who.Length];
        Assert.IsNull(FormationOrders.Walk.Give(_world, who, order, answers));
        return answers;
    }

    private (EntityId Group, EntityId Leader, EntityId[] Followers) CreateParty(params Vector3[] offsets)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [Places] });
        EntityId[] party = [.. offsets.Select(offset => CreateOn(_first, offset))];
        foreach (EntityId who in party)
        {
            _world.Attach(who, new Member(group));
        }
        _world.Land();
        return (group, party[0], party[1..]);
    }

    private EntityId GroupOf(EntityId who) => _world.View.TryGetGroup(who, out EntityId group) ? group : default;

    private bool IsWalking(EntityId who) => _world.View.TryGetWalk(who, out _);

    // Whoever is away from their place is sent there.
    private void Follow(int steps, EntityId[] followers, bool isLoaded = false, bool rides = false)
    {
        for (int step = 0; step < steps; step++)
        {
            foreach (EntityId follower in followers)
            {
                if (_world.View.TryGetFormationPlace(follower, out NavigationPlace place) && Vector3.Distance(place.Position, _world.View.GetPlace(follower).Position) > 0.5f)
                {
                    _world.Attach(follower, new KeepPlace(5));
                }
            }
            if (rides)
            {
                Ride(isLoaded);
            }
            else
            {
                Step(1);
            }
        }
    }

    private EntityId Walk(EntityId rider, EntityId platform, Vector3 offset, float speed = 3)
    {
        EntityId order = _world.Attach(rider, new MoveTo(new Walk(new NavigationPlace(At(platform, offset)), speed)));
        _world.Land();
        return order;
    }

    private EntityId AddStep(EntityId rider, MoveTo order)
    {
        EntityId step = _world.Attach(new Attach(rider, order) { Placing = Placing.AsStep });
        _world.Land();
        return step;
    }

    private void Send(EntityId rider, EntityId walk, Vector3 goal) =>
        _world.Request(_schema.Movement!.Redirect, new WalkRedirect(rider, walk, new(goal), Range: 0, Speed: 3));

    private void AssertNear(Vector3 offset, EntityId rider, EntityId platform, float within = 0.1f) =>
        Assert.AreEqual(0, Vector3.Distance(offset, OffsetOf(rider, platform)), within, $"{OffsetOf(rider, platform)}");

    private void Step(int steps, bool rides = false)
    {
        for (int step = 0; step < steps; step++)
        {
            if (rides)
            {
                Ride();
            }
            else
            {
                _world.Step();
                _world.Events.Deliver();
            }
        }
    }

    private bool CanWalkTo(EntityId rider, EntityId platform, Vector3 offset) => _world.View.CanWalkTo(rider, new NavigationPlace(At(platform, offset)), 0.1f);

    // Both leave together, each to where the other kind of landing is.
    private void Ride(bool isLoaded = false)
    {
        _step++;
        if (!_isMovedByRule)
        {
            _world.MovePlatform(MoveOfFirst());
        }
        float share = _step / (float)RideSteps;
        _world.MovePlatform(new(_second, Up + Aside + (High * (1 - share)), MathF.PI / 2 * (1 - share)) { HasArrived = share == 1 });
        _world.Step();
        _world.Events.Deliver();
        if (isLoaded)
        {
            Load(MakeNavigator(Regions));
        }
    }

    private MovePlatform MoveOfFirst() =>
        new(_first, Up + (High * (_step / (float)RideSteps)), MathF.PI / 2 * _step / RideSteps) { HasArrived = _step == RideSteps };

    private void Load(INavigator navigator)
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray(), navigator: navigator, avoidance: new DotRecastAvoidance(1f / TicksPerSecond));
        _world.ThrowsOnRuleError = true;
    }

    // An offset is from the middle of the deck, at the height of its floor.
    private Vector3 At(EntityId platform, Vector3 offset) => PlatformFrame.Of(_world.View.GetVolume(platform)).ToWorld(offset - Up);

    private Vector3 OffsetOf(EntityId rider, EntityId platform) => _world.View.Keep(_world.View.GetPlace(rider), platform).Place.Position + Up;

    private EntityId CreatePlatform(Vector3 at, float facing) => _world.Create(new NewEntity
    {
        Volume = new Volume(VolumeShape.Box(new Vector3(6, 2.2f, 6), facing), at + Up),
        Rules = [new Opens(at.Z == 0 ? 1UL : 2UL, at.Z == 0 ? 3UL : 4UL)],
    });

    private EntityId CreateOn(EntityId platform, Vector3 offset)
    {
        _world.Land();
        return CreateBody(At(platform, offset));
    }

    private EntityId CreateBox(Vector3 offset, float facing, bool isVolume)
    {
        Vector3 at = At(_first, offset);
        return _world.Create(isVolume
            ? new NewEntity { Volume = new Volume(VolumeShape.Box(BoxSize, facing), at + new Vector3(0, 0.5f, 0)), Rules = [new Closes()] }
            : new NewEntity { Body = new CylinderShape(0.5f, 1), Place = new NavigationPlace(at), Facing = facing, Rules = [new Closes()] });
    }

    private EntityId CreateBody(Vector3 at) =>
        _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(at) });

    private static DotRecastNavigator MakeNavigator(IReadOnlyList<NavigationMesh> regions)
    {
        DotRecastNavigator navigator = new(Settings);
        foreach (NavigationMesh region in regions)
        {
            navigator.Add(region);
        }
        return navigator;
    }

    private static NavigationGeometry Landing(float from, float to, Vector3 stop, float yaw)
    {
        List<Vector3> deck = [];
        List<int> triangles = [];
        AddFloor(deck, triangles, new(-3, 0, -3), new(3, 0, -1));
        AddFloor(deck, triangles, new(-3, 0, -1), new(-1, 0, 1));
        AddFloor(deck, triangles, new(1, 0, -1), new(3, 0, 1));
        AddFloor(deck, triangles, new(-3, 0, 1), new(3, 0, 3));
        List<Vector3> landing = [];
        List<int> floor = [];
        AddFloor(landing, floor, new(from, stop.Y, -6), new(to, stop.Y, 26));
        ulong first = stop.Y == 0 ? 1UL : 3UL;
        NavigationStop one = new() { Name = $"first {first}", Vertices = deck, Triangles = triangles, Position = stop, YawRadians = yaw };
        return new()
        {
            Vertices = landing,
            Triangles = floor,
            TriangleLayers = [1, 1],
            Stops = new Dictionary<ulong, NavigationStop> { [first] = one, [first + 1] = one with { Name = $"second {first}", Position = stop + Aside } },
        };
    }

    private static void AddFloor(List<Vector3> vertices, List<int> triangles, Vector3 least, Vector3 most)
    {
        int first = vertices.Count;
        vertices.AddRange([least, least with { Z = most.Z }, most, least with { X = most.X }]);
        triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
    }

    private sealed record Opens(ulong Low, ulong High) : RuleParameters;

    private sealed class OpensRule : Rule<Opens>, IOpenGround
    {
        public ulong? GetOpenGround(RuleAnswer rule) =>
            rule.World.IsOnTheWay(rule.Owner) ? null : rule.World.GetVolume(rule.Owner).Position.Y == Up.Y ? Parameters(rule).Low : Parameters(rule).High;
    }

    private sealed record Closes : RuleParameters;

    private sealed class ClosesRule : Rule<Closes>, IBlock
    {
        public Blocking GetBlocking(RuleAnswer rule) => Blocking.Ground;

        public Vector3? GetSize(RuleAnswer rule) => BoxSize;
    }

    private sealed record Counts : RuleParameters;

    private sealed class CountsRule(DeckGroundTests test) : Rule<Counts>, IReactTo<WalkBegan>, IRunEachStep
    {
        private readonly DeckGroundTests _test = test;

        public StepPhase Phase => StepPhase.Movement;

        public void Run(RuleContext rule) =>
            _test._stepsWithoutGround += rule.World.TryFindRoom(rule.Owner, rule.World.GetPlace(rule.Owner), 0, out _) ? 0 : 1;

        public void React(RuleContext rule, in WalkBegan happened) => _test._walksBegun++;
    }

    private sealed record Moves : RuleParameters;

    private sealed class MovesRule(DeckGroundTests test) : Rule<Moves>, IRunEachStep
    {
        private readonly DeckGroundTests _test = test;

        public StepPhase Phase => StepPhase.RunningOrders;

        public void Run(RuleContext rule)
        {
            if (_test._isMovedByRule)
            {
                rule.MovePlatform(_test.MoveOfFirst());
            }
        }
    }

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 10;
    }
}
