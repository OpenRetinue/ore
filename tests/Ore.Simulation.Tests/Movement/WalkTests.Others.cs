// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Movement;

/// <content>Walks among others.</content>
public sealed partial class WalkTests
{
    private const float Touching = 0.8f;

    [TestMethod]
    [DataRow("keeps its place", true)]
    [DataRow("may be moved", true)]
    [DataRow("is not in the way", false)]
    [DataRow("is dead", false)]
    [DataRow("is away", false)]
    [DataRow("is ignored", false)]
    public void WalkerGoesAroundWhoeverKeepsTheirPlace(string other, bool goesAround)
    {
        EntityId body = CreateAt(-3);
        EntityId standing = CreateAt(0);
        switch (other)
        {
            case "may be moved":
                _world.Attach(standing, new BlockerParameters(BodyBlocking.MayBeMoved));
                break;
            case "is not in the way":
                _world.Attach(standing, new BlockerParameters(BodyBlocking.NotInTheWay));
                _world.Attach(standing, new BlockerParameters(BodyBlocking.KeepsPlace));
                break;
            case "is dead":
                _world.Request(_life.Kill, new Kill(standing));
                break;
            case "is away":
                _world.Leave(standing);
                break;
        }
        _world.Attach(body, new Walk(At(3), speed: 1) { IgnoresOthers = other == "is ignored" });
        float nearest = float.PositiveInfinity;
        for (int step = 0; step < 200 && _told.Count == 0; step++)
        {
            Run(1, isLoaded: true);
            nearest = Math.Min(nearest, Vector3.Distance(_world.View.GetPlace(body).Position, Vector3.Zero));
        }
        Run(10, isLoaded: true);

        Assert.StartsWith("0 Arrived", _told.Single());
        Assert.AreEqual(goesAround, nearest > Touching - 1e-3f, $"{nearest}");
    }

    [TestMethod]
    public void WalkerGetsOutOfThoseAmongWhomItWasPut()
    {
        EntityId body = CreateAt(0);
        CreateAt(0.3f);
        CreateAt(-0.3f);
        CreateAt(new NavigationPlace(new(0, 0, 0.4f)));
        _world.Attach(body, new Walk(At(5), speed: 1));

        Run(80);

        Assert.StartsWith("0 Arrived", _told.Single());
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(0.1f, 0)]
    [DataRow(0.1f, 0.1f, DisplayName = "With a wall behind it")]
    public void WhoeverMayBeMovedMakesRoomForWhoeverIsPutThere(float x, float wall)
    {
        EntityId aside = CreateAt(x);
        _world.Attach(aside, new BlockerParameters(BodyBlocking.MayBeMoved));
        EntityId body = CreateAt(5);
        Run(1);
        _ground.Walls = new(wall > 0 ? wall : 9, 0, 9);
        _world.PutBodies([new(body, At(0))]);

        Run(10, isLoaded: true);

        AssertStands(Vector3.Zero, body);
        Assert.IsGreaterThan(0.78f, Vector3.Distance(Position(body), Position(aside)));
    }

    [TestMethod]
    public void WalkStopsNearAGoalWhereSomebodyStands()
    {
        _world.Attach(CreateAt(-5), new Walk(At(-0.4f), speed: 1));
        CreateAt(0);

        Run(150);

        Assert.StartsWith("0 StoppedNearGoal", _told.Single());
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2, DisplayName = "To the nearer of two goals")]
    public void WalkArrivesWithinItsRangeWhereSomebodyStandsAtTheEndOfItsPath(int goalCount)
    {
        EntityId body = CreateAt(-5);
        CreateAt(-1.5f);
        _world.Attach(body, new Walk([.. new[] { At(8), At(0) }.TakeLast(goalCount)], speed: 1, range: 1.5f));

        Run(150, isLoaded: true);

        Assert.StartsWith("0 Arrived", _told.Single());
        Assert.IsLessThan(1.6f, Position(body).Length());
    }

    [TestMethod]
    [DataRow(1, 0.2f)]
    [DataRow(2, 0)]
    public void WalkEndsWhereThoseWhoKeepTheirPlaceStandAtItsGoals(int goalCount, float range)
    {
        EntityId body = CreateAt(-5);
        NavigationPlace[] goals = [.. new[] { At(0), new NavigationPlace(new(0, 0, 1.5f)) }.Take(goalCount)];
        foreach (NavigationPlace goal in goals)
        {
            CreateAt(goal);
        }
        _world.Attach(body, new Walk(goals, speed: 3, range));

        Run(60 * TicksPerSecond);

        Assert.HasCount(1, _told);
    }

    [TestMethod]
    public void AvoidanceSeesTheOthersAsTheStepBeforeHasLeftThem()
    {
        EntityId body = CreateAt(0);
        EntityId walking = CreateAt(2);
        EntityId stopped = CreateAt(-3);
        CreateAt(new NavigationPlace(new(1, 3, 0)));
        _world.Attach(body, new Walk(new NavigationPlace(new(0, 0, 9)), speed: 1));
        _world.Attach(walking, new Walk(new NavigationPlace(new(2, 0, 9)), speed: 2));
        _world.Attach(stopped, new Walk(At(-9), speed: 1));
        Run(2, isLoaded: true);
        _world.Attach(stopped, new ClaimerParameters(_stunned.Name));
        _avoidance.Seen.Clear();

        Run(1);

        AvoidanceAgent[] seen = _avoidance.Seen[0];
        Assert.HasCount(2, seen, "Nobody on another floor is there.");
        Assert.AreEqual(0, Vector3.Distance(new(2, 0, 0.4f), seen[0].Position), 1e-5f);
        Assert.AreEqual(0, Vector3.Distance(new(0, 0, 2), seen[0].Velocity), 1e-5f);
        Assert.AreEqual(0, Vector3.Distance(new(0, 0, 2), seen[0].WantedVelocity), 1e-5f);
        Assert.IsFalse(seen[0].KeepsPlace);
        Assert.AreEqual(Vector3.Zero, seen[1].Velocity, "It was stopped.");
        Assert.IsTrue(seen[1].KeepsPlace);

        _world.PutBodies([new(walking, new NavigationPlace(new(2, 0, 1)))]);
        _world.Attach(walking, new Walk(new NavigationPlace(new(2, 0, 9)), speed: 2));
        _avoidance.Seen.Clear();
        Run(1);
        Assert.AreEqual(Vector3.Zero, _avoidance.Seen[0][0].Velocity, "A put is no movement.");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void ThoseWhoWerePutTogetherPartByTheirWeightsAndComeToRest(bool isLoaded)
    {
        EntityId heavy = CreateAt(0);
        EntityId light = CreateAt(10);
        EntityId keeping = CreateAt(-0.82f);
        _weights[heavy] = 3;
        _weights[light] = 1;
        _world.Attach(heavy, new BlockerParameters(BodyBlocking.MayBeMoved));
        _world.Attach(light, new BlockerParameters(BodyBlocking.MayBeMoved));
        Run(2, isLoaded);
        _world.PutBodies([new(light, At(0.4f)), new(heavy, At(0))]);

        Run(1, isLoaded);
        Assert.AreEqual(-0.02f, _world.View.GetPlace(heavy).Position.X, 1e-4f, "It stays out of the one behind it.");
        Assert.AreEqual(0.55f, _world.View.GetPlace(light).Position.X, 1e-4f);

        Run(30, isLoaded);
        Run(2);
        float apart = _world.View.GetPlace(light).Position.X - _world.View.GetPlace(heavy).Position.X;
        Assert.AreEqual(Touching, apart, 0.011f);
        Assert.AreEqual(-0.02f, _world.View.GetPlace(heavy).Position.X, 1e-3f);
        Assert.AreEqual(At(-0.82f), _world.View.GetPlace(keeping));
        Assert.IsEmpty(_world.BodyChanges);
    }

    [TestMethod]
    public void WhoeverFindsNoRoomBetweenOthersComesToRest()
    {
        EntityId body = CreateAt(5);
        _world.Attach(body, new BlockerParameters(BodyBlocking.MayBeMoved));
        CreateAt(new NavigationPlace(new(-0.1f, 0, -0.3f)));
        CreateAt(new NavigationPlace(new(0.8f, 0, -0.5f)));
        Run(1);
        _ground.Walls = new(0.8f, 0, 0.1f);
        _world.PutBodies([new(body, At(0.5f))]);

        Run(12 * TicksPerSecond);

        Assert.IsEmpty(_world.BodyChanges);
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, false, DisplayName = "It ignores others")]
    public void WalkerPushesWhoeverMayBeMoved(bool ignoresOthers, bool isPushed)
    {
        EntityId body = CreateAt(0);
        EntityId standing = CreateAt(new NavigationPlace(new(0.5f, 0, 0.3f)));
        Run(5);
        NavigationPlace before = _world.View.GetPlace(standing);
        _world.Attach(standing, new BlockerParameters(BodyBlocking.MayBeMoved));
        _world.Attach(body, new Walk(At(3), speed: 1) { IgnoresOthers = ignoresOthers });

        Run(1);

        Assert.AreEqual(isPushed, _world.View.GetPlace(standing) != before);
        BodyChange[] changes = [.. _world.BodyChanges.Where(change => change.Body == standing)];
        Assert.AreEqual(
            isPushed ? BodyChangeCauses.Pushed : BodyChangeCauses.None,
            changes.Select(change => change.Causes).FirstOrDefault());
        Assert.IsTrue(changes.All(change => change.Velocity == Vector3.Zero));
    }

    [TestMethod]
    public void WalkersPartOnTheWayAndWhenTheyStop()
    {
        EntityId left = CreateAt(0);
        EntityId right = CreateAt(0.5f);
        EntityId[] walks =
        [
            _world.Attach(left, new Walk(new NavigationPlace(new(0, 0, 9)), speed: 1)),
            _world.Attach(right, new Walk(new NavigationPlace(new(0.5f, 0, 9)), speed: 1)),
        ];

        Run(1);

        BodyChange change = _world.BodyChanges.Single(change => change.Body == left);
        Assert.IsTrue(change.Causes.HasFlag(BodyChangeCauses.Pushed | BodyChangeCauses.ByItself), $"{change.Causes}");
        Assert.IsLessThan(-0.01f, change.Place.Position.X);
        Assert.IsGreaterThan(-0.2f, change.Velocity.X, "Its feet do not follow the push.");
        Assert.AreEqual(0, change.Facing, 1e-4f, "It still faces where it wants to go.");

        _world.Attach(left, new BlockerParameters(BodyBlocking.MayBeMoved));
        _world.Attach(right, new BlockerParameters(BodyBlocking.MayBeMoved));
        _world.End(walks[0]);
        _world.End(walks[1]);
        Run(30);
        Assert.AreEqual(
            Touching, Vector3.Distance(_world.View.GetPlace(left).Position, _world.View.GetPlace(right).Position), 0.011f);
    }

    [TestMethod]
    public void WhoeverIsPushedKeepsItsOrdersAndHowItFaces()
    {
        EntityId body = CreateAt(0);
        EntityId held = CreateAt(new NavigationPlace(new(0.5f, 0, 0.3f)));
        Run(1);
        EntityId walk = _world.Attach(held, new Walk(At(9), speed: 1));
        EntityId face = _world.Attach(held, new Face(facing: -1));
        EntityId stun = _world.Attach(held, new ClaimerParameters(_stunned.Name));
        _world.Attach(held, new BlockerParameters(BodyBlocking.MayBeMoved));
        NavigationPlace before = _world.View.GetPlace(held);
        float facing = _world.View.GetFacing(held);
        _world.Attach(body, new Walk(At(3), speed: 1));

        Run(3, isLoaded: true);

        Assert.AreNotEqual(before, _world.View.GetPlace(held));
        Assert.AreEqual(facing, _world.View.GetFacing(held));
        Assert.IsTrue(_world.Exists(walk) && _world.Exists(face));

        _world.End(stun);
        Run(100);
        Assert.AreEqual(0, Vector3.Distance(At(9).Position, _world.View.GetPlace(held).Position), 1e-3f);
    }

    [TestMethod]
    public void WrongWeightIsReportedAndStopsNobodyElse()
    {
        EntityId wrong = CreateAt(0);
        EntityId walker = CreateAt(5);
        _weights[wrong] = 0;
        _world.Attach(wrong, new BlockerParameters(BodyBlocking.MayBeMoved));
        _world.Attach(walker, new Walk(At(9), speed: 1));
        EntityId thrown = CreateAt(-5);
        _weights[thrown] = 0;
        EntityId fling = _world.Attach(thrown, new Fling(0, distance: 1, seconds: 0.1f));
        _world.ThrowsOnRuleError = false;

        Run(1);

        Assert.IsInstanceOfType<InvalidOperationException>(_world.Errors[0].Exception);
        Assert.IsFalse(_world.Exists(fling));
        Assert.IsGreaterThan(5, _world.View.GetPlace(walker).Position.X);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Steered")]
    public void WhoseMoveTheGameFailsToRankStopsAndNobodyElse(bool isSteered)
    {
        _unsure = CreateAt(0);
        EntityId walker = CreateAt(5);
        EntityId move = _world.Attach(_unsure, isSteered ? new Steer(0, speed: 1) : new Walk(At(3), speed: 1));
        _world.Attach(walker, new Walk(At(9), speed: 1));
        _world.ThrowsOnRuleError = false;

        Run(1);
        Assert.HasCount(1, _world.Errors);
        Run(1);

        Assert.IsFalse(_world.Exists(move));
        Assert.AreEqual(5.2f, Position(walker).X, 0.01f);
    }

    [TestMethod]
    public void WhoeverHasPrecedenceIsNotToldOfThoseWhoMakeWay()
    {
        EntityId leader = CreateAt(0);
        EntityId follower = CreateAt(0.5f);
        EntityId standing = CreateAt(1.5f);
        EntityId aside = CreateAt(new NavigationPlace(new(-0.5f, 0, 0.3f)));
        _weights[aside] = 100;
        Run(1);
        _world.Attach(aside, new BlockerParameters(BodyBlocking.MayBeMoved));
        _world.Attach(leader, new Walk(new NavigationPlace(new(0, 0, 9)), speed: 1) { Precedence = 1 });
        _world.Attach(follower, new Walk(new NavigationPlace(new(0.5f, 0, 8)), speed: 1));
        _avoidance.Seen.Clear();

        Run(1, isLoaded: true);

        Vector3 Place(EntityId body) => _world.View.GetPlace(body).Position;
        Assert.AreEqual(0, Vector3.Distance(new(0, 0, 0.1f), Place(leader)), 1e-4f, "Nobody pushes it.");
        Assert.IsGreaterThan(0.51f, Place(follower).X);
        Assert.AreSequenceEqual([1.5f], _avoidance.Seen[0].Select(other => other.Position.X));
        Assert.Contains(0, _avoidance.Seen[1].Select(other => other.Position.X));
        Assert.AreEqual(1.5f, Place(standing).X);
        Assert.AreEqual(Touching, Place(aside).Length(), 1e-3f, "It gives way wholly, however heavy it is.");
    }

    [TestMethod]
    public void ThoseAtTheSamePointAreSeenInTheSameOrderAfterALoad()
    {
        EntityId walker = CreateAt(-3);
        EntityId removed = CreateAt(9);
        CreateAt(0, radius: 0.3f);
        CreateAt(0, radius: 0.4f);
        _world.Attach(walker, new Walk(At(5), speed: 1));
        _world.Remove(removed);
        _bodies.Remove(removed);

        Run(1, isLoaded: true);
        Run(1);

        Assert.HasCount(2, _avoidance.Seen);
        foreach (AvoidanceAgent[] seen in _avoidance.Seen)
        {
            Assert.AreSequenceEqual([0.3f, 0.4f], seen.Select(other => other.Radius));
        }
    }

    [TestMethod]
    public void WhoeverIsPushedFromBehindDoesNotWalkBackward()
    {
        EntityId slow = CreateAt(0);
        EntityId leader = CreateAt(new NavigationPlace(new(0, 0, -0.2f)));
        _world.Attach(slow, new Walk(new NavigationPlace(new(0, 0, 9)), speed: 0.5f));
        _world.Attach(leader, new Walk(new NavigationPlace(new(0, 0, 9)), speed: 2) { Precedence = 1 });

        Run(1);

        BodyChange change = _world.BodyChanges.Single(change => change.Body == slow);
        Assert.IsGreaterThanOrEqualTo(0, change.Velocity.Z);
        Assert.AreEqual(0, change.Facing, 1e-3f);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Some walk through each other")]
    public void CrowdWalksAsIfEachWalkerLookedAtAll(bool hasLayers)
    {
        SeesUpTo nearest = new(new DotRecastAvoidance(1f / TicksPerSecond).MostNeighbors);
        SeesUpTo all = new(int.MaxValue);

        List<Vector3[]> walked = WalkInACrowd(nearest, hasLayers);
        List<Vector3[]> expected = WalkInACrowd(all, hasLayers);

        for (int step = 0; step < expected.Count; step++)
        {
            Assert.AreSequenceEqual(expected[step], walked[step], $"Step {step}.");
        }
        Assert.IsLessThan(all.Seen * 3 / 4, nearest.Seen);
    }

    // On a grid, so that many are as far away as others. They differ in size, in whom they go before and in whether they stand.
    private static List<Vector3[]> WalkInACrowd(IAvoidance avoidance, bool hasLayers)
    {
        const int Side = 12;
        float[] radii = [0.2f, 0.35f, 0.4f, 0.6f];
        RuleSchemaBuilder rules = new();
        rules.AddMovement(new MovementOptions
        {
            Walks = Settings,
            AgentTypes = [Person, Large],
            BlockingOf = static (_, body) => body.Value % 3 == 0 ? BodyBlocking.MayBeMoved : BodyBlocking.KeepsPlace,
            AvoidanceLayersOf = hasLayers ? static (_, body) => body.Value % 2 == 0 ? 2u : 1u : null,
            AvoidanceMaskOf = hasLayers ? static (_, body) => body.Value % 2 == 0 ? 1u : uint.MaxValue : null,
        });
        World world = new(rules.Build(new ContentReader()), TicksPerSecond, seed: 1, navigator: new FlatGround(), avoidance: avoidance) { ThrowsOnRuleError = true };
        List<EntityId> people = [];
        for (int index = 0; index < Side * Side; index++)
        {
            Vector3 place = new Vector3((index % Side) - (Side / 2), 0, (index / Side) - (Side / 2)) * 0.875f;
            people.Add(world.Create(new NewEntity { Body = new CylinderShape(radii[index * 7 % radii.Length], 1.8f), Place = new(place) }));
            if (index % 7 != 0)
            {
                world.Attach(people[^1], new Walk(new NavigationPlace(-place), speed: 2) { Precedence = index % 5 == 0 ? 1 : 0 });
            }
        }
        List<Vector3[]> places = [];
        for (int step = 0; step < 60; step++)
        {
            world.Step();
            places.Add([.. people.Select(body => world.View.GetPlace(body).Position)]);
        }
        return places;
    }

    private sealed class SeesUpTo(int most) : IAvoidance
    {
        private readonly DotRecastAvoidance _avoidance = new(1f / TicksPerSecond);

        public int MostNeighbors => most;

        public long Seen { get; private set; }

        public Vector3 ProposeVelocity(
            in AvoidanceAgent walker, ReadOnlySpan<AvoidanceAgent> neighbors, ReadOnlySpan<GroundEdge> edges, float maxSpeed, bool forcesItsWay)
        {
            Seen += neighbors.Length;
            return _avoidance.ProposeVelocity(walker, neighbors, edges, maxSpeed, forcesItsWay);
        }
    }

    private sealed record BlockerParameters(BodyBlocking Blocking) : RuleParameters;

    private sealed class Blocker(WalkTests test) : Rule<BlockerParameters>
    {
        private readonly WalkTests _test = test;

        protected internal override IEnumerable<Claim> GetClaims(BlockerParameters parameters, EntityId owner) =>
            [_test._movement.Blocking.On(owner, parameters.Blocking)];
    }

    // Nobody gives way, and it notes whom each walker was told of.
    private sealed class Avoiding : IAvoidance
    {
        public List<AvoidanceAgent[]> Seen { get; } = [];

        public Vector3 ProposeVelocity(
            in AvoidanceAgent walker,
            ReadOnlySpan<AvoidanceAgent> neighbors,
            ReadOnlySpan<GroundEdge> edges,
            float maxSpeed,
            bool forcesItsWay)
        {
            Seen.Add(neighbors.ToArray());
            float seconds = 1f / TicksPerSecond;
            Vector3 velocity = walker.WantedVelocity + Avoidance.Push(walker, neighbors, seconds);
            return Avoidance.KeepOut(walker, neighbors, velocity, maxSpeed, seconds);
        }
    }
}
