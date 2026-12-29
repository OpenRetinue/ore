// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Orders;

/// <summary>Orders that walk, on a real navigation mesh.</summary>
[TestClass]
public sealed partial class OrderedWalkTests
{
    private const int TicksPerSecond = 20;
    private const float Reach = 1.6f;

    private static readonly StackId Line = new("orders") { IsLine = true };
    private static readonly CylinderShape Person = new(0.4f, 1.8f);

    private readonly List<string> _told = [];
    private readonly List<EntityId> _bodies = [];
    private readonly Dictionary<EntityId, int> _swings = [];
    private readonly RuleSchema _schema;
    private readonly BodyMovement _movement;
    private readonly ActorOrders _orders;
    private readonly Life _life;
    private readonly ConditionKind _stunned;
    private readonly Wall _wall = new();
    private CountingNavigator _navigator;
    private World _world;
    private double _attackLimit = 100;

    // Those of a pack pass through each other and avoid all others.
    private readonly HashSet<EntityId> _pack = [];
    private float _turnRate = float.PositiveInfinity;
    private EntityId _led;
    private EntityId _goesFirst;

    public OrderedWalkTests()
    {
        GameSetup setup = new(new MemoryContentFiles());
        RuleSchemaBuilder rules = setup.Rules;
        _life = rules.AddLife(new Full());
        _movement = rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 3,
                BlockedSeconds = 6,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.6f,
                NearGoalSeconds = 1.5f,
            },
            AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
            TurnRateOf = (_, _) => _turnRate,
            AvoidanceLayersOf = (_, body) => _pack.Contains(body) ? 2u : 1u,
            AvoidanceMaskOf = (_, body) => _pack.Contains(body) ? 1u : uint.MaxValue,
            PathPriorityOf = (_, body) => body == _led ? 1 : 0,
            PrecedenceOf = (_, body) => body == _goesFirst ? 1 : 0,
        });
        _orders = rules.AddOrders(new OrderOptions { Line = Line, AttackLimit = (_, _) => _attackLimit });
        rules.AddGroups(new GroupOptions());
        rules.AddVolumes(new VolumeOptions());
        _face = rules.AddFormations(new FormationOptions { SpeedFactor = (_, _, distance) => distance > 2 ? 1.3f : 1 });
        _stunned = rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        rules.AddEngineRule("ore:turn-to", 1, new TurnToRule(Line));
        rules.AddRule("attack", 1, new AttackRule(), OrderedForms.Default.AttackOrderState);
        rules.AddRule("swing", 1, new SwingRule(this));
        rules.AddRule("giver", 1, new GiverRule(_told));
        rules.AddRule("stun", 1, new StunRule(_stunned));
        rules.AddRule("fickle", 1, new FickleRule());
        rules.AddRule("leader", 1, new LeaderRule());
        rules.AddRule("make-way", 1, new MakeWayRule(_movement.Blocking));
        Assert.IsTrue(setup.TryBuild(out _schema!, out _));
        (_navigator, _world) = CreateWorld([]);
    }

    [TestMethod]
    public void MoveToEndsOnArrivalOrFailsWithTheReason()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        Give(body, new MoveTo(new Walk(At(3, 0), 3)));
        Run(2);
        AssertTold("Finished");
        Assert.AreEqual(3, PositionOf(body).X, 0.1f);

        Give(body, new MoveTo(new Walk(At(40, 0), 3)));
        Run(1);
        AssertTold("Failed: no way leads there");

        // A key takes the body from the order.
        Give(body, new MoveTo(new Walk(At(-5, 0), 3)));
        Run(0.5f);
        _world.Attach(body, new Steer(0, 2));
        Run(0.2f);
        AssertTold("Failed: something else moves them");
    }

    [TestMethod]
    [DataRow(true, 4f, 0f, 1f, false, DisplayName = "Below a closed door")]
    [DataRow(true, -4f, 0f, 1f, false, DisplayName = "Below a closed door from the other side")]
    [DataRow(true, 4f, 0f, 1f, true, DisplayName = "Below a door that closes on the way")]
    [DataRow(false, 4f, 0.6f, 0.4f, false, DisplayName = "Close beside a crate")]
    public void AWalkToWhereNobodyCanStandEndsNearEnough(bool isDoor, float from, float goal, float nearEnough, bool closesOnTheWay)
    {
        (_navigator, _world) = CreateWorld(isDoor ? [(-10, -0.2f, -1.5f, 0.2f), (1.5f, -0.2f, 10, 0.2f)] : []);
        NavigationObstacle closed = new(new(0, 0.5f, 0), isDoor ? new(3.2f, 1, 0.4f) : new(1, 1, 1), 0);
        if (!closesOnTheWay)
        {
            _navigator.SetObstacle(1, closed);
        }
        EntityId body = CreateAt(0, from);
        Give(body, new MoveTo(new Walk(At(0, goal), 3)) { NearEnough = nearEnough });
        Run(0.5f, isLoaded: true);
        _navigator.SetObstacle(1, closed);
        Run(3, isLoaded: true);

        AssertTold("Finished");
        Assert.AreEqual(MathF.Sign(from), MathF.Sign(PositionOf(body).Z));
        Assert.IsLessThan(nearEnough + 0.06f, Vector3.Distance(PositionOf(body) with { Y = 0 }, new(0, 0, goal)));
    }

    [TestMethod]
    public void NearEnoughIsForAWalkWithoutAWayAndNoFartherThanItSays()
    {
        (_navigator, _world) = CreateWorld([(-10, -0.2f, -1.5f, 0.2f), (1.5f, -0.2f, 10, 0.2f)]);
        _navigator.SetObstacle(1, new(new(0, 0.5f, 0), new(3.2f, 1, 0.4f), 0));
        EntityId body = CreateAt(0, 4);
        Give(body, new MoveTo(new Walk(At(0, 0), 3)) { NearEnough = 0.3f });
        Run(0.2f);
        AssertTold("Failed: no way leads there");
        Assert.AreEqual(4, PositionOf(body).Z);

        EntityId near = CreateAt(1, 0.8f);
        Give(near, new MoveTo(new Walk(At(1, 0), 3)) { NearEnough = 1 });
        Run(0.2f);
        AssertTold("Finished");
        Assert.AreEqual(At(1, 0.8f).Position, PositionOf(near));

        _navigator.RemoveObstacle(1);
        Give(body, new MoveTo(new Walk(At(0, 0), 3)) { NearEnough = 1 });
        Run(3);
        AssertTold("Finished");
        Assert.AreEqual(0, PositionOf(body).Z, 0.1f);
    }

    [TestMethod]
    public void WhoeverIsPutSomewhereGivesUpTheWalkAndStaysThere()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        Give(body, new MoveTo(new Walk(At(5, 0), 3)));
        Run(0.2f);
        _world.PutBodies([new(body, At(0, 3))]);
        Run(1);

        AssertTold("Failed: they were put somewhere else");
        Assert.AreEqual(At(0, 3).Position, PositionOf(body));
    }

    [TestMethod]
    [DataRow(false, 0.5f, DisplayName = "On the way")]
    [DataRow(true, 0.05f, DisplayName = "While it chooses its place")]
    public void ABriefSteerEndsAnApproach(bool takesPlace, float after)
    {
        EntityId body = CreateAt(0, 0);
        EntityId target = CreateAt(2.9f, 0);
        _world.Step();
        EntityId approach = _world.Attach(body, new Approach(target, 1, 3) { TakesPlace = takesPlace });
        Run(after);
        Assert.IsTrue(ActorOrders.TryGetApproach(_world.View, body, out CurrentApproach current));
        Assert.AreEqual(takesPlace ? ApproachStep.Chooses : ApproachStep.Follows, current.Step);

        EntityId steer = _world.Attach(body, new Steer(MathF.PI, 2));
        _world.Step();
        _world.End(steer);
        _world.Step();

        Assert.IsFalse(_world.Exists(approach));
    }

    [TestMethod]
    [DataRow("replaced", false)]
    [DataRow("its body is removed", false)]
    [DataRow("ended", true)]
    [DataRow("stunned", true)]
    public void AnOrderToTurnEndsAlsoWithoutWhatTurnsThem(string what, bool turns)
    {
        EntityId body = CreateAt(0, 0);
        EntityId behind = CreateAt(0, -3);
        _turnRate = 3;
        _world.Step();
        EntityId order = _world.Attach(body, new TurnTo(new Face(behind)));
        _world.Step();
        Assert.IsTrue(_world.Exists(order));
        switch (what)
        {
            case "replaced":
                _world.Attach(body, new Face(facing: 0));
                break;
            case "its body is removed":
                _world.Remove(behind);
                break;
            case "ended":
                List<EntityId> rules = [];
                _world.View.FindRules(body, rules);
                _world.End(rules.Find(rule => _world.View.GetParameters(rule) is Face));
                break;
            default:
                EntityId stun = _world.Attach(body, new Stun());
                Run(1);
                Assert.IsTrue(_world.Exists(order));
                _world.End(stun);
                break;
        }
        Run(2);
        Assert.IsFalse(_world.Exists(order));
        Assert.AreEqual(turns ? MathF.PI : 0, MathF.Abs(_world.View.GetFacing(body)), turns ? 0.05f : 2.5f);
    }

    [TestMethod]
    public void MoveToWaitsForAThrowAndGoesOnAfterAnOrderInFrontOfIt()
    {
        EntityId body = CreateAt(0, 0);
        _world.Attach(body, new Fling(0, 2, 1));
        _world.Step();
        Give(body, new MoveTo(new Walk(At(6, 0), 3)));
        Run(0.5f);
        Assert.AreEqual(0, PositionOf(body).X, 1e-3f);
        Run(1);
        Assert.IsGreaterThan(0.9f, PositionOf(body).X);

        _world.Attach(body, new Fling(0, 2, 0.5f));
        _world.Attach(new Attach(body, new MoveTo(new Walk(At(0, 0), 3))) { Placing = Placing.InFront });
        Run(6);
        Assert.AreEqual(0, Vector3.Distance(new(6, 0, 0), PositionOf(body)), 0.2f);
        AssertTold("Finished");
    }

    [TestMethod]
    [DataRow(0, 6, 6)]
    [DataRow(0.5f, 6, 6)]
    [DataRow(2f, 2, 6)]
    public void AWalkArrivesInTimeAndCatchesUpAtUpToTwiceItsFirstSpeed(float heldUpSeconds, float atItsTime, float later)
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        Give(body, new MoveTo(new Walk(At(6, 0), 3) { ArrivesAt = _world.View.Tick + (3 * TicksPerSecond) }));
        Run(1);
        Assert.AreEqual(2, PositionOf(body).X, 0.05f);
        if (heldUpSeconds > 0)
        {
            _world.Attach(body, new Fling(0, 2, heldUpSeconds));
        }
        Run(2, isLoaded: true);
        Assert.AreEqual(atItsTime, PositionOf(body).X, 0.15f);
        Run(1.2f);
        Assert.AreEqual(later, PositionOf(body).X, 0.15f);
    }

    // A held button gives a new place ten times a second, and first takes the body out of an attack.
    [TestMethod]
    public void BodyGoesOnWithoutABreakFromOneOrderToTheNext()
    {
        EntityId target = CreateAt(9, 0);
        EntityId body = CreateAt(-9, 0);
        _world.Attach(body, new AttackOrder(target));
        Run(1);
        float before = PositionOf(body).X;
        Assert.IsGreaterThan(-8, before);
        EntityId last = default;
        for (int step = 0; step < 40; step++)
        {
            if (step % 2 == 0)
            {
                last = _world.Attach(body, new MoveTo(new Walk(At(1 + (step / 20f), 0), 3)));
            }
            Run(1f / TicksPerSecond);
            Assert.AreEqual(3f / TicksPerSecond, PositionOf(body).X - before, 0.01f, $"Step {step}");
            before = PositionOf(body).X;
        }
        int searches = _navigator.Searches;
        EntityId again = _world.Attach(body, new MoveTo(new Walk(At(1 + (38 / 20f), 0), 3)));
        Run(0.2f);
        Assert.IsTrue(_world.Exists(last));
        Assert.IsFalse(_world.Exists(again));
        Assert.AreEqual(searches, _navigator.Searches);
    }

    [TestMethod]
    public void SameOrderFromSomebodyElseTakesTheOrderOver()
    {
        EntityId body = CreateAt(0, 0);
        _world.Step();
        MoveTo order = new(new Walk([At(5, 0), At(-8, 0)], 3));
        Give(body, order);
        _world.Step();
        EntityId own = _world.Attach(body, new MoveTo(new Walk([At(5, 0), At(-8, 0)], 3)));
        _world.Step();
        Assert.IsTrue(_world.Exists(own));
        AssertTold("Replaced");
    }

    [TestMethod]
    public void AGroupOrderedAgainEachSecondBeginsNothingAnewAndOnlyAsManyAttackAsMay()
    {
        _attackLimit = 5;
        EntityId target = CreateAt(0, 0);
        EntityId[] attackers = [.. Enumerable.Range(0, 8).Select(index => CreateAt(-7 - (index / 4), (index % 4) - 1.5f))];
        for (int second = 0; second < 10; second++)
        {
            foreach (EntityId body in attackers)
            {
                _world.Attach(body, new AttackOrder(target));
            }
            Run(1, isLoaded: true);
        }
        Assert.HasCount(5, _swings);
        AssertThatNobodyOverlaps([.. _swings.Keys]);
        Vector3[] before = [.. attackers.Select(PositionOf)];
        int searches = _navigator.Searches;
        _swings.Clear();
        foreach (EntityId body in attackers)
        {
            _world.Attach(body, new AttackOrder(target));
        }
        Run(2, isLoaded: true);
        Assert.AreSequenceEqual(before, attackers.Select(PositionOf));
        Assert.IsTrue(_swings.Values.All(count => count == 4), "A swing began anew.");
        Assert.AreEqual(searches, _navigator.Searches);

        // One who dies leaves room for somebody who waits.
        EntityId striking = _swings.Keys.First();
        _world.Request(_life.Kill, new Kill(striking));
        _swings.Clear();
        Run(6, isLoaded: true);
        Assert.HasCount(5, _swings);
    }

    [TestMethod]
    public void AttackersStandOnlyWhereTheyCanAndFollowATargetThatWalks()
    {
        // The target stands at a wall, and another wall is close behind that.
        (_navigator, _world) = CreateWorld([(-1, 0.7f, 10, 1)]);
        EntityId target = CreateAt(0, 0);
        EntityId[] attackers = [.. Enumerable.Range(0, 4).Select(index => CreateAt(-3.2f, index - 1.5f))];
        foreach (EntityId body in attackers)
        {
            _world.Attach(body, new AttackOrder(target));
        }
        // Whoever finds their place taken in the same step chooses another one at once.
        Run(0.5f, isLoaded: true);
        Assert.HasCount(4, _world.View.GetClaims(target, _orders.Places).ToArray());
        // From starts that differ by millimetres, 99 of 100 have all struck after 11 s.
        Run(11.5f, isLoaded: true);
        Assert.HasCount(4, _swings);
        Assert.IsTrue(attackers.All(body => PositionOf(body).Z < 0.7f), "Somebody stands behind the wall.");
        AssertThatNobodyOverlaps(attackers);

        int searches = _navigator.Searches;
        _world.Attach(target, new Walk(At(-8, -5), speed: 1.5f));
        Run(7, isLoaded: true);
        // Five looks a second, each with a path for where the target is now and one more if that was reached before the next look.
        Assert.IsLessThanOrEqualTo(4 * 7 * 5 * 2, _navigator.Searches - searches);
        Run(3, isLoaded: true);
        searches = _navigator.Searches;
        _swings.Clear();
        Run(1, isLoaded: true);
        Assert.HasCount(4, _swings);
        // Whoever the target walked up to strikes from nearer than the others.
        Assert.IsTrue(attackers.All(body => Vector3.Distance(PositionOf(body), PositionOf(target)) is > 0.78f and < Reach + 0.25f));
        Assert.AreEqual(searches, _navigator.Searches);
    }

    [TestMethod]
    public void AttackerWhoIsShutInBesideTheTargetStrikesFromWhereTheyStand()
    {
        (_navigator, _world) = CreateWorld([(-1, 0.7f, 10, 1)]);
        EntityId target = CreateAt(0, 0);
        foreach ((float x, float z) in ((float, float)[])[(-1.59f, -0.42f), (-1.52f, 0.51f), (-1.09f, -1.16f)])
        {
            _world.Attach(CreateAt(x, z), new AttackOrder(target));
            Run(1, isLoaded: true);
        }
        EntityId inside = CreateAt(-0.62f, -0.52f);
        _world.Attach(inside, new AttackOrder(target));

        Run(4, isLoaded: true);

        Assert.IsTrue(_swings.ContainsKey(inside), $"{PositionOf(inside)}");
        // The place that they did not get to is free for somebody else.
        Assert.IsTrue(ActorOrders.TryGetApproach(_world.View, inside, out CurrentApproach approach));
        PlaceAround here = PlaceAround.Toward(PositionOf(target), PositionOf(inside), Reach, 0);
        Assert.AreEqual(here.Direction, approach.Place!.Value.Direction, 0.01f);
        Assert.Contains(approach.Place.Value, _world.View.GetClaimValues(target, _orders.Places).ToArray());
        // They go on to their place once the target has left.
        _world.PutBodies([new(target, At(6, -6))]);
        Run(6, isLoaded: true);
        Assert.AreEqual(Reach, Vector3.Distance(PositionOf(inside), PositionOf(target)), 0.25f);
    }

    [TestMethod]
    public void WhoeverFollowsATargetThatWalksKeepsTheirWalkAndTurnsIt()
    {
        EntityId target = CreateAt(-6, 0);
        EntityId follower = CreateAt(-9, 0);
        _world.Attach(follower, new Approach(target, 1, 1));
        _world.Attach(target, new Walk(At(9, 0), speed: 1.5f));
        Run(0.5f, isLoaded: true);
        Assert.IsTrue(_world.View.TryGetWalk(follower, out CurrentWalk first));
        Run(3, isLoaded: true);
        Assert.IsTrue(_world.View.TryGetWalk(follower, out CurrentWalk walk));
        Assert.AreEqual(first.Walk, walk.Walk);
        Assert.IsGreaterThan(first.Goal!.Value.Position.X + 2, walk.Goal!.Value.Position.X);
    }

    // One search fills a step, and a wall is in the way of all.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhoeverHasThePriorityBeginsToAttackBeforeACrowdHasItsPaths(bool isLed)
    {
        (_navigator, _world) = CreateWorld([(-0.2f, -10, 0.2f, 8)]);
        _navigator.NodesOfASearch = 1_000_000;
        for (int i = 0; i < 10; i++)
        {
            _world.Attach(CreateAt(-6, (1.5f * i) - 8), new Walk(At(6, (1.5f * i) - 8), speed: 1));
        }
        EntityId target = CreateAt(3, 0);
        EntityId attacker = CreateAt(-3, 0);
        _led = isLed ? attacker : default;
        _world.Step();
        _world.Attach(attacker, new Approach(target, 1, 3));

        Run(0.2f);

        Assert.AreEqual(isLed, PositionOf(attacker) != At(-3, 0).Position);
    }

    [TestMethod]
    public void CrowdOnUnevenGroundTurnsHardlyMoreThanOnLevelGround()
    {
        float level = TurnOfACrowd(static x => 0);
        float uneven = TurnOfACrowd(static x => 0.5f * MathF.Sin(x * 1.2f));

        Assert.IsLessThan(1.5f * level, uneven);
    }

    // How far each of two groups who walk through each other turns in a step, in degrees.
    private float TurnOfACrowd(Func<float, float> heightAt)
    {
        const int Lines = 41;
        List<Vector3> vertices = [];
        List<int> triangles = [];
        for (int line = 0; line < Lines; line++)
        {
            float x = -10 + (line * 0.5f);
            vertices.AddRange([new(x, heightAt(x), -10), new(x, heightAt(x), 10)]);
            if (line > 0)
            {
                int first = 2 * (line - 1);
                triangles.AddRange([first, first + 1, first + 2, first + 2, first + 1, first + 3]);
            }
        }
        (_navigator, _world) = CreateWorld(
            new NavigationGeometry { Vertices = vertices, Triangles = triangles, TriangleLayers = [.. Enumerable.Repeat(1u, triangles.Count / 3)] }, []);
        List<EntityId> walkers = [];
        for (int index = 0; index < 16; index++)
        {
            float side = index < 8 ? -7.5f : 7.5f;
            EntityId body = _world.Create(new NewEntity
            {
                States = [_life.WithValue(10)],
                Body = Person,
                Place = new(new(side, heightAt(side), (index % 8) - 3.5f + (index * 0.01f))),
            });
            _world.Attach(body, new Walk(new NavigationPlace(new(-side, heightAt(-side), ((index + 3) % 8) - 3.5f)), speed: 3));
            walkers.Add(body);
        }
        Run(0.15f);
        float turned = 0;
        int steps = 0;
        for (int step = 0; step < 6 * TicksPerSecond; step++)
        {
            float[] before = [.. walkers.Select(_world.View.GetFacing)];
            _world.Step();
            for (int index = 0; index < walkers.Count; index++)
            {
                if (_world.View.TryGetWalk(walkers[index], out _))
                {
                    turned += Math.Abs(MathF.IEEERemainder(_world.View.GetFacing(walkers[index]) - before[index], MathF.Tau));
                    steps++;
                }
            }
        }
        return turned / steps * 180 / MathF.PI;
    }

    [TestMethod]
    public void StunnedAttackerKeepsTheirPlaceAndOnlyAStunThatEndsLetsThemStrike()
    {
        EntityId target = CreateAt(0, 0);
        EntityId body = CreateAt(-4, 0);
        _world.Attach(body, new AttackOrder(target));
        Run(3);
        EntityId stun = _world.Attach(body, new Stun());
        Run(1);
        Assert.HasCount(1, _world.View.GetClaims(target, _orders.Places).ToArray());
        _swings.Clear();
        Run(1);
        Assert.IsEmpty(_swings);
        _world.End(stun);
        Run(1, isLoaded: true);
        Assert.HasCount(1, _swings);
        _world.Attach(body, new Fling(MathF.PI, 2, 0.5f));
        Run(0.5f, isLoaded: true);
        _swings.Clear();
        Run(2, isLoaded: true);
        Assert.HasCount(1, _swings);
        Assert.IsTrue(_movement.Blocking is { } kind && _world.View.GetClaimValues(body, kind).Contains(BodyBlocking.KeepsPlace));
    }

    [TestMethod]
    public void ArcherStopsWhereTheTargetCanBeSeen()
    {
        // The wall hides the target from the south, and the way leads around its western end.
        (_navigator, _world) = CreateWorld([(-3, -0.2f, 10, 0.2f)]);
        EntityId target = CreateAt(0, 3);
        EntityId archer = CreateAt(0, -3);
        _world.Attach(archer, new AttackOrder(target) { Range = 8 });
        Run(1);
        Assert.IsEmpty(_swings);
        Run(5, isLoaded: true);
        Assert.HasCount(1, _swings);
        Assert.IsTrue(_world.View.IsClear(archer, target));
        Assert.IsGreaterThan(3, Vector3.Distance(PositionOf(archer), PositionOf(target)));

        Vector3 before = PositionOf(archer);
        _world.PutBodies([new(target, At(8, 3))]);
        _swings.Clear();
        Run(0.2f);
        _swings.Clear();
        Run(3, isLoaded: true);
        Assert.AreNotEqual(before, PositionOf(archer));
        Assert.HasCount(1, _swings);
    }

    [TestMethod]
    public void ApproachToAPointEndsWhereItCanBeSeen()
    {
        (_navigator, _world) = CreateWorld([(-3, -0.2f, 10, 0.2f)]);
        EntityId archer = CreateAt(0, -3);
        _world.Attach(archer, new Approach(At(0, 3), 8, 3) { NeedsSight = true });
        Run(6, isLoaded: true);
        Vector3 stood = PositionOf(archer);
        Assert.IsTrue(_world.View.IsClear(stood + new Vector3(0, 1.6f, 0), new Vector3(0, 0.9f, 3)));
        Assert.IsGreaterThan(3, Vector3.Distance(stood, new Vector3(0, 0, 3)));
        Run(1);
        Assert.AreEqual(stood, PositionOf(archer));
    }

    [TestMethod]
    public void ApproachToAPointThatIsNeverSeenEndsAndToSomebodyHiddenWaits()
    {
        (_navigator, _world) = CreateWorld([]);
        // It is all around the point and in nobody's way.
        _wall.Boxes = [(-0.1f, 2.9f, 0.1f, 3.1f)];
        List<Refusal?> why = [];
        _world.Events.Listen<Ended>(ended => why.Add(ended.Event.Why));
        EntityId target = CreateAt(0, 3);
        EntityId archer = CreateAt(0, -3);
        EntityId waiting = _world.Attach(archer, new Approach(target, 8, 3) { TakesPlace = false, NeedsSight = true });
        Run(6);
        Assert.IsTrue(_world.Exists(waiting));
        _world.Remove(target);
        Run(1);
        _world.Events.Deliver();
        why.Clear();

        EntityId ending = _world.Attach(archer, new Approach(At(0, 3), 8, 3) { NeedsSight = true });
        Run(6);
        _world.Events.Deliver();

        Assert.IsFalse(_world.Exists(ending));
        Assert.Contains(static one => one?.Reason == "no way leads there", why);
    }

    [TestMethod]
    public void AttackFailsWhenItCannotGoOn()
    {
        (_navigator, _world) = CreateWorld([(4, -10, 4.4f, 10)]);
        EntityId body = CreateAt(0, 0);
        EntityId behind = CreateAt(7, 0);
        EntityId target = CreateAt(3, 0);
        _world.Step();
        Give(body, new AttackOrder(behind));
        Run(1);
        AssertTold("Failed: no way leads there");

        Give(body, new AttackOrder(target));
        Run(3);
        Assert.HasCount(1, _swings);
        _world.Attach(body, new Steer(MathF.PI, 2));
        Run(0.5f);
        AssertTold("Failed: something else moves them");
        Assert.IsFalse(_world.View.Has(target, _orders.Places));

        Give(body, new AttackOrder(target));
        Run(1);
        _world.Remove(target);
        Run(0.5f);
        AssertTold("Failed: gone");

        target = CreateAt(3, 0);
        Give(body, new AttackOrder(target));
        Run(1);
        EntityId stun = _world.Attach(body, new Stun());
        Run(0.5f);
        _world.Remove(target);
        Run(0.5f);
        _world.End(stun);
        Run(0.1f);
        AssertTold("Failed: gone");
    }

    [TestMethod]
    public void ApproachThatHasEndedByItsFirstAnswerDoesNothing()
    {
        EntityId body = CreateAt(0, 0);
        EntityId target = CreateAt(5, 0);
        _world.Step();
        _world.Attach(body, new Fickle(target));
        _world.Step();
        Assert.IsFalse(_world.View.Has(target, _orders.Places));
    }

    [TestMethod]
    public void WhoeverWasStoppedBySomebodyWhoWaitsGoesOnOnceThatOneIsGone()
    {
        (_navigator, _world) = CreateWorld([(-2.1f, -10, -1.9f, -0.5f), (-2.1f, 0.5f, -1.9f, 10)]);
        EntityId waits = CreateAt(-2, 0);
        _world.Attach(waits, new Approach(CreateAt(0.5f, 0), Reach, 3) { AttackWeight = 1000 });
        EntityId target = CreateAt(7, 0);
        EntityId attacker = CreateAt(-8, 0);
        _world.Attach(attacker, new AttackOrder(target));
        Run(15, isLoaded: true);
        Assert.IsLessThan(-2, PositionOf(attacker).X);

        _world.Remove(waits);
        Run(7, isLoaded: true);

        Assert.IsTrue(_swings.ContainsKey(attacker), $"{PositionOf(attacker)}");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhoeverIsOnAWalkOfTheGameToNearTheTargetStillReachesThem(bool takesPlace)
    {
        EntityId target = CreateAt(8, 0);
        EntityId attacker = CreateAt(-8, 0);
        _world.Attach(attacker, new Walk(At(7.5f, 0), 3));
        Run(0.2f);
        _world.Attach(attacker, new Approach(target, Reach, 3) { TakesPlace = takesPlace });
        Run(7);

        Assert.IsTrue(ActorOrders.TryGetApproach(_world.View, attacker, out CurrentApproach present) && present.IsInReach);
    }

    private static NavigationPlace At(float x, float z) => new(new(x, 0, z));

    // A floor of 20 m by 20 m, with walls that reach from the first corner to the second one.
    private (CountingNavigator Navigator, World World) CreateWorld((float X, float Z, float ToX, float ToZ)[] walls)
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        AddBox(-10, -10, 10, 10, 0);
        foreach ((float x, float z, float toX, float toZ) in walls)
        {
            AddBox(x, z, toX, toZ, 3);
        }
        NavigationGeometry geometry = new()
        {
            Vertices = vertices,
            Triangles = triangles,
            TriangleLayers = [.. Enumerable.Repeat(1u, triangles.Count / 3)],
        };
        return CreateWorld(geometry, walls);

        // The top and the four sides.
        void AddBox(float x, float z, float toX, float toZ, float height)
        {
            AddQuad(new(x, height, z), new(x, height, toZ), new(toX, height, toZ), new(toX, height, z));
            if (height > 0)
            {
                AddQuad(new(x, 0, z), new(x, height, z), new(toX, height, z), new(toX, 0, z));
                AddQuad(new(x, 0, toZ), new(toX, 0, toZ), new(toX, height, toZ), new(x, height, toZ));
                AddQuad(new(x, 0, z), new(x, 0, toZ), new(x, height, toZ), new(x, height, z));
                AddQuad(new(toX, 0, z), new(toX, height, z), new(toX, height, toZ), new(toX, 0, toZ));
            }
        }

        void AddQuad(Vector3 one, Vector3 two, Vector3 three, Vector3 four)
        {
            int first = vertices.Count;
            vertices.AddRange([one, two, three, four]);
            triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
    }

    private static World Start(World world)
    {
        world.ThrowsOnRuleError = true;
        return world;
    }

    private (CountingNavigator Navigator, World World) CreateWorld(
        NavigationGeometry geometry, (float X, float Z, float ToX, float ToZ)[] walls)
    {
        CountingNavigator navigator = new(new DotRecastNavigator(NavigationMesh.Build(geometry, new NavigationMeshSettings())));
        _wall.Boxes = walls;
        _bodies.Clear();
        return (navigator, Start(new World(
            _schema, TicksPerSecond, seed: 1, navigator: navigator, avoidance: new DotRecastAvoidance(1f / TicksPerSecond), physics: new(_wall))));
    }

    private void Run(float seconds, bool isLoaded = false)
    {
        for (int step = 0; step < MathF.Round(seconds * TicksPerSecond); step++)
        {
            _world.Step();
            if (isLoaded)
            {
                StateSnapshot snapshot = _world.CreateSnapshot();
                _world.CopyTo(snapshot);
                using MemoryStream json = new();
                using (Utf8JsonWriter writer = new(json))
                {
                    snapshot.Write(writer);
                }
                _world = Start(World.Load(
                    _schema, json.ToArray(), navigator: _navigator, avoidance: new DotRecastAvoidance(1f / TicksPerSecond), physics: new(_wall)));
            }
        }
    }

    private EntityId CreateAt(float x, float z)
    {
        EntityId body = _world.Create(new NewEntity { States = [_life.WithValue(10)], Body = Person, Place = At(x, z) });
        _world.Land();
        _bodies.Add(body);
        return body;
    }

    private Vector3 PositionOf(EntityId body) => _world.View.GetPlace(body).Position;

    private void Give(EntityId body, MoveTo order) => _world.Attach(body, new Giver(order, null));

    private void Give(EntityId body, AttackOrder order) => _world.Attach(body, new Giver(null, order));

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }

    private void AssertThatNobodyOverlaps(EntityId[] bodies)
    {
        for (int one = 0; one < bodies.Length; one++)
        {
            for (int other = 0; other < one; other++)
            {
                Assert.IsGreaterThan(0.78f, Vector3.Distance(PositionOf(bodies[one]), PositionOf(bodies[other])));
            }
        }
    }
}
