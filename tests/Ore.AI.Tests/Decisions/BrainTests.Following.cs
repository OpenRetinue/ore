// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.AI.Tests.Decisions;

public sealed partial class BrainTests
{
    [TestMethod]
    [DataRow(true, DisplayName = "in a formation")]
    [DataRow(false, DisplayName = "without a formation")]
    public void FollowersSetOutAndStopWithTheirLeaderOneAfterTheOther(bool isInFormation)
    {
        const int StepsPerRank = 5;
        Formation formation = new([new FormationPlace(0, 2), new FormationPlace(-2, 2), new FormationPlace(2, 2)]);
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = isInFormation ? [formation] : [] });
        EntityId leader = CreateAt(0, -10, new Member(group));
        Brain brain = new([new KeepNear(2.5f, 4) { SecondsPerRank = (float)StepsPerRank / TicksPerSecond }]) { Period = 2 };
        EntityId[] followers = [CreateAt(0, -12, brain, new Member(group)), CreateAt(-1.5f, -12, brain, new Member(group)), CreateAt(1.5f, -12, brain, new Member(group))];
        Run(2.5f, leader);
        Vector3[] before = [.. followers.Select(PositionOf)];
        EntityId order = _world.Attach(leader, new MoveTo(new Walk(At(0, 10), 4)));
        int[] began = new int[followers.Length];
        for (int step = 1; step <= 25; step++)
        {
            Run(1f / TicksPerSecond, leader);
            for (int i = 0; i < followers.Length; i++)
            {
                began[i] = began[i] == 0 && Vector3.Distance(before[i], PositionOf(followers[i])) > 0.02f ? step : began[i];
            }
        }
        for (int i = 0; i < followers.Length; i++)
        {
            // One step for the event, and one for the order.
            Assert.IsInRange((i * StepsPerRank) + 1, ((i + 1) * StepsPerRank) + 2, began[i]);
        }
        Assert.AreEqual(followers.Length, began.Distinct().Count());

        _world.End(order);
        Run(0.9f, leader);
        foreach (EntityId follower in followers)
        {
            Assert.IsTrue(!_world.View.TryGetWalk(follower, out CurrentWalk walk) || Vector3.Distance(walk.Goal!.Value.Position, PositionOf(leader)) < 3);
        }
    }

    [TestMethod]
    [DataRow(true, true, DisplayName = "after a journey of all")]
    [DataRow(true, false, DisplayName = "after the leader was away alone")]
    [DataRow(false, true, DisplayName = "after all were put elsewhere")]
    public void AFollowerGoesOnFollowingAtOnce(bool leaves, bool isPut)
    {
        // Two pieces of ground without a way between them.
        _ground = NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = [new(-20, 0, -20), new(-20, 0, 20), new(-5, 0, 20), new(-5, 0, -20), new(5, 0, -20), new(5, 0, 20), new(20, 0, 20), new(20, 0, -20)],
                Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7],
                TriangleLayers = [1, 1, 1, 1],
            },
            new NavigationMeshSettings());
        // The formation and the follower look every five steps.
        for (int phase = 0; phase < 5; phase++)
        {
            Build();
            EntityId group = CreateGroup();
            EntityId leader = CreateAt(-10, -15, new Member(group));
            EntityId follower = CreateAt(-10, -17, new Brain([new KeepNear(2, 4)]), new Member(group));
            Step(20 + phase);
            _world.Attach(leader, new MoveTo(new Walk(At(-10, 0), 4)));
            Step(20);
            Assert.IsTrue(Has<KeepPlace>(follower));
            EntityId[] leaving = !leaves ? [] : isPut ? [leader, follower] : [leader];
            Array.ForEach(leaving, who => _world.Leave(who));
            Step(leaves ? 10 : 0);
            if (isPut)
            {
                _world.PutBodies([new BodyPlacement(leader, At(12, -15)), new BodyPlacement(follower, At(12, -17))]);
                Step(1);
            }
            Array.ForEach(leaving, who => _world.Return(who));
            Step(1);
            _world.Attach(leader, new MoveTo(new Walk(At(isPut ? 12 : -10, 15), 4)));
            for (int step = 0; step < 3 * TicksPerSecond; step++)
            {
                Step(1);
                Assert.IsLessThan(6, Vector3.Distance(PositionOf(leader), PositionOf(follower)), $"Phase {phase}, step {step}");
            }
        }

        void Step(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                _world.Step();
            }
        }
    }

    [TestMethod]
    [DataRow(0.6f)]
    [DataRow(2)]
    public void AFollowerWhosePlaceIsTakenRestsBesideIt(float distance)
    {
        _avoidsNobody = true;
        EntityId group = CreateGroup();
        EntityId leader = CreateAt(0, 0, new Member(group));
        EntityId stays = CreateAt(0, -2);
        EntityId follower = CreateAt(0, -8, new Brain([new KeepNear(distance, 4)]), new Member(group));
        Run(4, follower);
        _orders.Clear();
        Run(10, follower);

        int triesAgain = _orders.Count(static order => order == nameof(KeepPlace)) - 1;
        Assert.IsLessThanOrEqualTo(distance < 0.8f ? 2 : 0, triesAgain, string.Join(',', _orders));
        Assert.AreEqual(new Vector3(0, PositionOf(stays).Y, -2), PositionOf(stays));
        float apart = Vector3.Distance(PositionOf(follower), PositionOf(stays));
        Assert.IsTrue(apart is > 0.75f and < 1.1f, $"{apart}");
    }

    [TestMethod]
    [DataRow(false, DisplayName = "whoever waits for their turn reacts as soon as without it")]
    [DataRow(true, DisplayName = "whoever is about to react does so no sooner")]
    public void SettingOutWithTheLeaderChangesNoReaction(bool isNoticedFirst)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true });
        EntityId leader = CreateAt(0, -10, new Member(group));
        Brain brain = new([new AttackThreat(), new KeepNear(5, 4) { SecondsPerRank = 0.25f }]) { ReactionSeconds = isNoticedFirst ? 1 : 0, ReactionSpreadSeconds = 0.3f };
        EntityId[] followers = [.. Enumerable.Range(-3, 6).Select(x => CreateAt(x, -12, new Sight(30, Period: 0.05f), brain, new Member(group)))];
        Run(2, leader);
        MoveTo order = new(new Walk(At(0, 15), 4));
        if (!isNoticedFirst)
        {
            _world.Attach(leader, order);
            Run(0.1f, leader);
        }
        _ = CreateEnemy(0, -5);
        Run(0.1f, leader);
        if (isNoticedFirst)
        {
            _world.Attach(leader, order);
            Run(0.8f, leader);
            Assert.IsFalse(followers.Any(Has<Fight>));
        }
        Run(0.6f, leader);
        Assert.IsTrue(followers.All(Has<Fight>));
    }

    [TestMethod]
    [TestCategory("Slow")]
    public void FollowersWithoutAFormationKeepUpWithALeaderWhoWalksOn()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true });
        EntityId leader = CreateAt(-15, 10, new Member(group));
        EntityId[] followers = [CreateAt(-17, 11, Companion, new Member(group)), CreateAt(-17, 9, Companion, new Member(group))];
        _world.Attach(leader, new MoveTo(new Walk(At(15, 10), 3.5f)));
        Run(1.5f, leader);
        int idle = 0;
        for (int step = 0; step < 6 * TicksPerSecond; step++)
        {
            Vector3[] before = [.. followers.Select(PositionOf)];
            Run(1f / TicksPerSecond, leader);
            for (int i = 0; i < followers.Length; i++)
            {
                idle += Vector3.Distance(before[i], PositionOf(followers[i])) < 0.02f ? 1 : 0;
                Assert.IsLessThan(6, Vector3.Distance(PositionOf(leader), PositionOf(followers[i])));
            }
        }
        Assert.IsLessThan(12, idle);
        Run(4, leader);
        Assert.IsTrue(followers.All(follower => Vector3.Distance(PositionOf(leader), PositionOf(follower)) < 3));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ABrainThinksAgainAfterAChangeOfLeaderOnlyIfOneOfItsChoicesWakesOnIt(bool wakes)
    {
        _wakesOnLeader = wakes;
        EntityId group = _world.Create(new NewEntity { IsGroup = true });
        _ = CreateAt(0, 0, new Member(group));
        EntityId next = CreateAt(2, 0, new Member(group));
        EntityId member = CreateAt(4, 0, new Member(group), new Brain([new CountAsks()]) { Period = 2 });
        for (int step = 0; step < 2 * TicksPerSecond && _asks == 0; step++)
        {
            Run(1f / TicksPerSecond, member);
        }
        int before = _asks;
        _world.SetLeader(new SetLeader(group, next));
        Run(0.5f, member);
        Assert.AreEqual(wakes ? before + 1 : before, _asks);
    }

    [TestMethod]
    public void FollowersStandStillWhileAPlatformCarriesTheirLeaderAndAfterIt()
    {
        EntityId group = CreateGroup();
        Brain follows = new([new KeepNear(1, 4)]);
        EntityId leader = CreateAt(0, 0, new Member(group));
        EntityId[] followers = [.. Enumerable.Range(1, 4).Select(index => CreateAt(-index, 0, follows, new Member(group)))];
        EntityId platform = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new(7, 2.2f, 7)), new Vector3(0, 1, 0)) });
        Run(3, leader);
        // Two are on the way to their places as it leaves, one of them on the deck.
        EntityId late = followers[^1];
        _world.PutBodies([new(followers[0], At(3, 3)), new(late, At(-8, 0))]);
        Run(0.3f, leader);
        Assert.AreEqual(2, followers.Count(who => _world.View.TryGetWalk(who, out _)));

        EntityId[] aboard = [leader, .. followers[..^1]];
        Vector3[] stood = [];
        for (int step = 1; step <= 60; step++)
        {
            float share = Math.Min(step / 40f, 1);
            if (step <= 40)
            {
                _world.MovePlatform(new(platform, new(12 * share, 1 + (3 * MathF.Sin(MathF.PI * share)), 0), MathF.PI / 2 * share) { HasArrived = step == 40 });
            }
            Run(1f / TicksPerSecond, leader);
            stood = step == 1 ? PlacesOnDeck() : stood;
            Assert.IsTrue(step <= 10 || followers.All(who => !_world.View.TryGetWalk(who, out _)), $"Somebody walks in step {step}.");
        }
        Assert.IsTrue(stood.Zip(PlacesOnDeck()).All(static pair => Vector3.Distance(pair.First, pair.Second) < 1e-3f));

        _world.Attach(leader, new MoveTo(new Walk(At(12, 8), 4)));
        Run(1, leader);
        Assert.IsTrue(_world.View.TryGetWalk(late, out _));

        Vector3[] PlacesOnDeck()
        {
            Volume deck = _world.View.GetVolume(platform);
            return [.. aboard.Select(who => new PlatformFrame(deck.Position, deck.Shape.Facing).ToDeck(PositionOf(who)))];
        }
    }

    [TestMethod]
    [DataRow(true, DisplayName = "in a formation")]
    [DataRow(false, DisplayName = "without a formation")]
    public void WhoeverFollowsWalksAfterTheOtherOnTheDeckOfAPlatformOnTheWay(bool isInFormation)
    {
        NavigationStop stop = new()
        {
            Name = "stop",
            Position = Vector3.Zero,
            Vertices = [new(-5, 0, -5), new(-5, 0, 5), new(5, 0, 5), new(5, 0, -5)],
            Triangles = [0, 1, 2, 0, 2, 3],
        };
        NavigationGeometry geometry = new()
        {
            Vertices = [new(-10, 0, -5), new(-10, 0, 5), new(-5, 0, 5), new(-5, 0, -5)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1u, 1u],
            Stops = new Dictionary<ulong, NavigationStop> { [1] = stop },
        };
        _ground = NavigationMesh.Build(geometry, new NavigationMeshSettings());
        Build();
        EntityId platform = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new(10, 2.2f, 10)), new Vector3(0, 1, 0)), Rules = [new Stops()] });
        _world.Step();
        EntityId group = CreateGroup();
        RuleParameters[] belongs = isInFormation ? [new Member(group)] : [];
        EntityId leader = CreateAt(-4, 0, belongs);
        EntityId follower = CreateAt(-4, isInFormation ? -2 : -1, [new Brain([new KeepNear(1, 4)]), .. isInFormation ? belongs : [new Guard(leader)]]);
        Ride(10);
        Assert.IsEmpty(_orders);

        _world.Attach(leader, new MoveTo(new Walk(new NavigationPlace(Frame().ToWorld(new(4, -1, 3))), 3)));
        Ride(80);

        AssertOrders(isInFormation ? "KeepPlace" : "MoveTo", "none");
        Assert.AreEqual(0, Vector3.Distance(new(4, -1, 3), Frame().ToDeck(PositionOf(leader))), 0.2f);
        Assert.AreEqual(isInFormation ? 2 : 1, Vector3.Distance(PositionOf(leader), PositionOf(follower)), 0.6f);

        void Ride(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                Volume deck = _world.View.GetVolume(platform);
                _world.MovePlatform(new(platform, deck.Position + new Vector3(0.3f, 0.1f, 0), deck.Shape.Facing + 0.01f));
                Run(1f / TicksPerSecond, follower);
            }
        }

        PlatformFrame Frame()
        {
            Volume deck = _world.View.GetVolume(platform);
            return new(deck.Position, deck.Shape.Facing);
        }
    }

    private sealed record Stops : RuleParameters;

    private sealed class StopsRule : Rule<Stops>, IOpenGround
    {
        public ulong? GetOpenGround(RuleAnswer rule) => rule.World.IsOnTheWay(rule.Owner) ? null : 1;
    }
}
