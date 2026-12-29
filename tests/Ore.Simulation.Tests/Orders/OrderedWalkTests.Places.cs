// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Orders;

public sealed partial class OrderedWalkTests
{
    [TestMethod]
    public void AttackerWhoIsKeptALittleOutsideTheirPlaceStrikes()
    {
        EntityId target = CreateAt(0, 0);
        // Stands in the way and keeps the attacker 15 cm too far out.
        _world.Attach(CreateAt(-0.95f, 0), new AttackOrder(target) { Range = 8 });
        Run(0.5f);
        EntityId body = CreateAt(-4, 0);
        _world.Attach(body, new AttackOrder(target));
        Run(8);
        Assert.IsGreaterThan(Reach + 0.1f, Vector3.Distance(PositionOf(body), PositionOf(target)));
        Assert.IsTrue(_swings.ContainsKey(body));
    }

    [TestMethod]
    [DataRow(0.7f * Reach, 0f, DisplayName = "as the order begins")]
    [DataRow(Reach, 0.5f, DisplayName = "since the target has come to them")]
    public void WhoeverIsNearerThanTheirPlaceStrikesWithoutAStep(float away, float comes)
    {
        EntityId target = CreateAt(0, 0);
        EntityId body = CreateAt(-away, 0);
        _world.Attach(body, new AttackOrder(target));
        Run(comes > 0 ? 1 : 0, isLoaded: true);
        Vector3 before = PositionOf(body);
        int swings = _swings.GetValueOrDefault(body);
        _world.PutBodies([new(target, At(-comes, 0))]);
        for (int step = 0; step < 2 * TicksPerSecond; step++)
        {
            Run(1f / TicksPerSecond, isLoaded: true);
            Assert.IsFalse(_world.View.TryGetWalk(body, out _), $"Step {step}");
        }

        Assert.AreEqual(before, PositionOf(body));
        Assert.IsGreaterThanOrEqualTo(swings + 3, _swings[body]);
    }

    [TestMethod]
    public void WhoeverWaitsForRoomStrikesAsSoonAsTheTargetHasComeToThem()
    {
        (_navigator, _world) = CreateWorld([(-10, 0.8f, 10, 1.1f), (-10, -1.1f, 10, -0.8f), (1, -1, 1.3f, 1)]);
        EntityId target = CreateAt(0, 0);
        _world.Attach(CreateAt(-Reach, 0), new AttackOrder(target));
        Run(1);
        EntityId waits = CreateAt(-4, 0);
        _world.Attach(waits, new AttackOrder(target));
        Run(5);
        Vector3 before = PositionOf(waits);
        _world.PutBodies([new(target, At(before.X - 1.1f, 0))]);
        Run(0.3f);

        Assert.IsTrue(ActorOrders.TryGetApproach(_world.View, waits, out CurrentApproach approach) && approach.IsInReach);
        Assert.AreEqual(before, PositionOf(waits));
    }

    [TestMethod]
    public void OfTwoWhoStandInOneSpotNearTheTargetOneMakesRoom()
    {
        EntityId target = CreateAt(0, 0);
        EntityId[] both = [CreateAt(-1.1f, 0), CreateAt(-1.1f, 0.05f)];
        Vector3[] before = [.. both.Select(PositionOf)];
        _world.Attach(target, new Leader(both[0], both[1]));
        Run(4, isLoaded: true);

        Assert.HasCount(2, _swings);
        Assert.ContainsSingle(both.Where((body, index) => PositionOf(body) == before[index]));
        AssertThatNobodyOverlaps(both);
    }

    [TestMethod]
    [DataRow(6f, DisplayName = "from afar")]
    [DataRow(0.3f, DisplayName = "from inside the target")]
    public void WhoeverIsNotFreeBesideTheTargetYetGoesToTheirPlace(float away)
    {
        EntityId target = CreateAt(0, 0);
        EntityId body = CreateAt(-away, 0);
        _world.Attach(body, new AttackOrder(target));
        Run(4, isLoaded: true);

        Assert.IsTrue(_swings.ContainsKey(body));
        Assert.AreEqual(Reach, Vector3.Distance(PositionOf(body), PositionOf(target)), 0.1f);
    }

    [TestMethod]
    public void WhoeverIsStillOnAnotherWalkBesideTheTargetStopsThereToStrike()
    {
        EntityId target = CreateAt(0, 0);
        EntityId body = CreateAt(-1.1f, -1);
        _world.Attach(body, new Walk(At(-1.1f, 8), 3));
        Run(0.3f);
        Vector3 before = PositionOf(body);
        _world.Attach(body, new Approach(target, Reach, 3));
        Run(1);

        Assert.IsTrue(ActorOrders.TryGetApproach(_world.View, body, out CurrentApproach approach) && approach.IsInReach);
        Assert.IsLessThan(0.3f, Vector3.Distance(before, PositionOf(body)));
    }

    [TestMethod]
    public void AttackerTakesTheNearestPlaceWhereNobodyStands()
    {
        EntityId target = CreateAt(0, 0);
        CreateAt(-Reach, 0);
        EntityId body = CreateAt(-5, 0.1f);
        _world.Attach(body, new AttackOrder(target));
        Run(4, isLoaded: true);
        Assert.IsTrue(_swings.ContainsKey(body), $"{PositionOf(body)}");
        Assert.IsLessThan(1.3f, Vector3.Distance(PositionOf(body), new(-Reach, 0, 0)));
    }

    [TestMethod]
    public void AttackersWithoutRoomWaitUntilSomebodyMakesRoom()
    {
        // The target stands at the end of a corridor.
        (_navigator, _world) = CreateWorld([(-10, 0.8f, 10, 1.1f), (-10, -1.1f, 10, -0.8f), (1, -1, 1.3f, 1)]);
        EntityId target = CreateAt(0, 0);
        foreach (int index in Enumerable.Range(0, 4))
        {
            _world.Attach(CreateAt(-3 - index, 0), new AttackOrder(target));
        }
        Run(5, isLoaded: true);
        EntityId first = Assert.ContainsSingle(_swings).Key;
        Assert.HasCount(1, _world.View.GetClaims(target, _orders.Attackers).ToArray());
        _world.Remove(first);
        _swings.Clear();
        Run(5, isLoaded: true);
        Assert.AreNotEqual(first, Assert.ContainsSingle(_swings).Key);
    }

    [TestMethod]
    public void LongerWeaponStrikesFromTheSecondRowInACorridor()
    {
        (_navigator, _world) = CreateWorld([(-10, 0.9f, 10, 1.2f), (-10, -1.2f, 10, -0.9f), (1, -1, 1.3f, 1)]);
        EntityId target = CreateAt(0, 0);
        EntityId first = CreateAt(-3, 0);
        EntityId second = CreateAt(-5, 0);
        _world.Attach(first, new AttackOrder(target));
        Run(1, isLoaded: true);
        _world.Attach(second, new AttackOrder(target) { Reach = 2.6f });

        Run(6, isLoaded: true);

        Assert.IsTrue(_swings.ContainsKey(first));
        Assert.IsTrue(_swings.ContainsKey(second), $"{PositionOf(second)}");
    }

    [TestMethod]
    public void AttackersWhoAreThrownDoNotWakeEachOther()
    {
        EntityId target = CreateAt(0, 0);
        EntityId[] attackers = [.. Enumerable.Range(0, 3).Select(index => CreateAt(-5, index - 1))];
        foreach (EntityId body in attackers)
        {
            _world.Attach(body, new Fling(0, 1, 1));
        }
        _world.Step();
        foreach (EntityId body in attackers)
        {
            _world.Attach(body, new AttackOrder(target));
        }
        Run(6, isLoaded: true);
        Assert.HasCount(3, _swings);
    }

    [TestMethod]
    public void AttackerWhoCannotGetToTheNearestPlaceTriesAnother()
    {
        EntityId target = CreateAt(0, 0);
        // They stand in the way to the nearest place, side by side.
        _world.Attach(CreateAt(-2.2f, -0.41f), new AttackOrder(target) { Range = 8 });
        _world.Attach(CreateAt(-2.2f, 0.41f), new AttackOrder(target) { Range = 8 });
        Run(0.5f);
        EntityId body = CreateAt(-5, 0);
        _world.Attach(body, new AttackOrder(target));
        Run(30);
        Assert.IsTrue(_swings.ContainsKey(body), $"{PositionOf(body)}");
    }

    [TestMethod]
    public void AsManyFitBesideAWallFromWhereverTheFirstComes()
    {
        (_navigator, _world) = CreateWorld([(-10, 0.7f, 10, 1)]);
        EntityId target = CreateAt(0, 0);
        EntityId body = CreateAt(-6, -6);
        List<PlaceAround> free = [];
        List<int> counts = [];
        for (float direction = -MathF.PI; direction < MathF.PI; direction += 0.1f)
        {
            PlacesAround.FindFree(_world.View, _orders.Places, target, new(direction, Reach, 0.43f), free, who: body);
            counts.Add(free.Count);
        }

        Assert.AreEqual(counts.Max(), counts.Min(), string.Join(' ', counts));
    }

    [TestMethod]
    public void AsManyFitAroundATargetInAPoolThatTheyMayNotEnterAsOnOpenGround()
    {
        int onOpenGround = CountFree();
        // A floor of 20 m by 20 m around a pool of 2 m by 2 m.
        List<int> triangles = [4, 5, 6, 4, 6, 7];
        for (int side = 0; side < 4; side++)
        {
            int next = (side + 1) % 4;
            triangles.AddRange([side, next, next + 4, side, next + 4, side + 4]);
        }
        (_navigator, _world) = CreateWorld(
            new NavigationGeometry
            {
                Vertices = [.. ((float[])[10, 1]).SelectMany(static half => (Vector3[])[new(-half, 0, -half), new(-half, 0, half), new(half, 0, half), new(half, 0, -half)])],
                Triangles = triangles,
                TriangleLayers = [2, 2, .. Enumerable.Repeat(1u, 8)],
            },
            []);

        Assert.IsFalse(_navigator.CanStand(0, At(0, 0), 0));
        Assert.AreEqual(onOpenGround, CountFree());

        int CountFree()
        {
            List<PlaceAround> free = [];
            PlacesAround.FindFree(_world.View, _orders.Places, CreateAt(0, 0), new(0, Reach, 0.43f), free, who: CreateAt(-6, 0));
            return free.Count;
        }
    }

    [TestMethod]
    public void PlacesAroundATargetOnClosedGroundAreOnItsSideOfAWall()
    {
        (_navigator, _world) = CreateWorld([(-10, 0.6f, 10, 1)]);
        EntityId target = CreateAt(0, -0.2f);
        EntityId body = CreateAt(-6, 6);
        _navigator.SetObstacle(1, new(new(0, 0.5f, -0.2f), new(0.8f, 1, 0.8f), 0));
        List<PlaceAround> free = [];
        PlacesAround.FindFree(_world.View, _orders.Places, target, new(0, 1.8f, 0.43f), free, who: body);

        Assert.IsNotEmpty(free);
        Assert.IsTrue(free.TrueForAll(place => place.GetPosition(PositionOf(target)).Z < 0.6f), string.Join(' ', free));
    }

    [TestMethod]
    public void GroundThatChangesWithinAStepChangesThePlacesAroundATarget()
    {
        (_navigator, _world) = CreateWorld([(-10, 0.7f, 10, 1)]);
        EntityId target = CreateAt(0, 0);
        EntityId body = CreateAt(-6, -6);
        int atTheWall = CountPlaces();
        _navigator.SetObstacle(1, new(new(0, 1, -1.5f), new(4, 2, 1), 0));
        int between = CountPlaces();
        _navigator.RemoveObstacle(1);

        Assert.IsLessThan(atTheWall, between);
        Assert.AreEqual(atTheWall, CountPlaces());

        int CountPlaces()
        {
            List<PlaceAround> free = [];
            PlacesAround.FindFree(_world.View, _orders.Places, target, new(0, Reach, 0.43f), free, who: body);
            return free.Count;
        }
    }

    [TestMethod]
    public void AsManyAttackersAsFitAllGetPlacesWhenTheyComeFromAllSidesAtOnce()
    {
        EntityId target = CreateAt(0, 0);
        List<PlaceAround> free = [];
        PlacesAround.FindFree(_world.View, _orders.Places, target, new(0, Reach, 0.43f), free);
        const float Apart = 2.4f;
        EntityId[] attackers = [.. free.Select((_, index) => index * Apart).Select(turn => CreateAt(3.5f * MathF.Sin(turn), 3.5f * MathF.Cos(turn)))];
        foreach (EntityId body in attackers)
        {
            _world.Attach(body, new AttackOrder(target));
        }
        Run(0.5f, isLoaded: true);

        Assert.HasCount(attackers.Length, _world.View.GetClaims(target, _orders.Places).ToArray());
    }

    [TestMethod]
    public void AttackersWithRoomToSpareTakeThePlacesInFrontOfThem()
    {
        EntityId target = CreateAt(0, 0);
        PlaceAround place = new(0, Reach, 0.43f);
        float apart = 1.5f * place.GetAngleTo(place)!.Value;
        float[] turns = [0, apart, 2 * apart, 3 * apart];
        foreach (float turn in turns)
        {
            _world.Attach(CreateAt(3.5f * MathF.Sin(turn), 3.5f * MathF.Cos(turn)), new AttackOrder(target));
        }
        Run(0.5f, isLoaded: true);

        float[] taken = [.. _world.View.GetClaimValues(target, _orders.Places).ToArray().Select(static taken => taken.Direction)];
        Assert.HasCount(turns.Length, taken);
        foreach (float turn in turns)
        {
            Assert.IsTrue(taken.Any(direction => Math.Abs(Turning.Normalize(direction - turn)) < 0.02f), $"{turn} is not among {string.Join(' ', taken)}");
        }
    }

    [TestMethod]
    public void OneOfThoseAtTheirPlacesGivesRoomOnceSomebodyWaitsForIt()
    {
        EntityId target = CreateAt(0, 0);
        EntityId Attack(float turn)
        {
            EntityId attacker = CreateAt(2.8f * MathF.Sin(turn), 2.8f * MathF.Cos(turn));
            _world.Attach(attacker, new AttackOrder(target) { Reach = 0.9f });
            return attacker;
        }
        // Six fit, and none in the quarters between four.
        EntityId[] present = [.. Enumerable.Range(0, 4).Select(index => Attack(index * MathF.PI / 2))];
        Run(4, isLoaded: true);
        Vector3[] before = [.. present.Select(PositionOf)];
        Assert.HasCount(present.Length, _swings);
        EntityId late = Attack(MathF.PI / 4);
        Run(6, isLoaded: true);

        Assert.IsTrue(_swings.ContainsKey(late));
        Assert.ContainsSingle(present.Where((attacker, index) => Vector3.Distance(PositionOf(attacker), before[index]) > 0.2f));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhoeverHasSettledGivesRoomOnceSomebodyWaitsForItUnlessTheirStyleSaysNo(bool givesRoom)
    {
        // Two fit side by side in the corridor, and nobody beside one who stands in the middle.
        (_navigator, _world) = CreateWorld([(-10, 0.9f, 10, 1.2f), (-10, -1.2f, 10, -0.9f), (1, -1, 1.3f, 1)]);
        EntityId target = CreateAt(0, 0);
        EntityId first = CreateAt(-1, 0);
        _world.Attach(first, new ApproachStyle { GivesRoom = givesRoom });
        _world.Attach(first, new AttackOrder(target) { SettleSeconds = 0 });
        Run(3, isLoaded: true);
        Vector3 settled = PositionOf(first);
        Run(3, isLoaded: true);
        Assert.AreEqual(settled, PositionOf(first));

        EntityId second = CreateAt(-6, 0);
        _world.Attach(second, new AttackOrder(target));
        _swings.Clear();
        Run(6, isLoaded: true);

        Assert.AreEqual(givesRoom, _swings.ContainsKey(second), $"{PositionOf(first)} {PositionOf(second)}");
        Assert.AreEqual(givesRoom, settled != PositionOf(first));
        // A blow takes half a second, and none was put off.
        Assert.IsGreaterThanOrEqualTo(11, _swings[first]);
    }

    [TestMethod]
    public void WhoeverHasGivenRoomSettlesAsSoonAsEverWhenTheyAreHeldUpLater()
    {
        (_navigator, _world) = CreateWorld([(-10, 0.9f, 10, 1.2f), (-10, -1.2f, 10, -0.9f), (1, -1, 1.3f, 1)]);
        EntityId target = CreateAt(0, 0);
        EntityId first = CreateAt(-1, 0);
        _world.Attach(first, new AttackOrder(target) { SettleSeconds = 0 });
        Run(3);
        EntityId second = CreateAt(-6, 0);
        _world.Attach(second, new AttackOrder(target));
        Run(6);
        Assert.IsTrue(_swings.ContainsKey(second));
        Vector3 place = PositionOf(first);

        // Somebody stands at their place, and they beside it.
        _world.Remove(second);
        _world.PutBodies([new(first, At(place.X, -place.Z))]);
        CreateAt(place.X, place.Z);
        Run(1);

        Assert.IsFalse(_world.View.TryGetWalk(first, out _), $"{place} {PositionOf(first)}");
    }

    [TestMethod]
    [DataRow(-Reach, 20, DisplayName = "Somebody stands in the only place")]
    [DataRow(-4f, 5, DisplayName = "Somebody stands in the only way to it")]
    public void AttackerWhoLookedInVainWaitsUntilSomebodyGoesAway(float x, float seconds)
    {
        (_navigator, _world) = CreateWorld([(-10, 0.8f, 10, 1.1f), (-10, -1.1f, 10, -0.8f), (1, -1, 1.3f, 1)]);
        EntityId target = CreateAt(0, 0);
        EntityId other = CreateAt(x, 0);
        EntityId body = CreateAt(-8, 0);
        _world.Attach(body, new AttackOrder(target));
        Run(seconds, isLoaded: true);
        for (int step = 0; step < 200; step++)
        {
            Run(0.05f, isLoaded: true);
            Assert.IsFalse(_world.View.TryGetWalk(body, out _), $"Step {step} at {PositionOf(body)}");
        }

        _world.Remove(other);
        Run(6, isLoaded: true);

        Assert.IsTrue(_swings.ContainsKey(body), $"{PositionOf(body)}");
    }

    [TestMethod]
    public void AttackerWhoIsShutOffSeesAWayThatOpensAtAnyTime()
    {
        const float LeastSeconds = 1.5f;
        for (int step = 0; step < 50; step++)
        {
            // Beside the one who stands in the only way is a niche, which is closed at first.
            (_navigator, _world) = CreateWorld([
                (-10, 0.8f, -5.2f, 2.2f), (-2.8f, 0.8f, 10, 2.2f), (-5.2f, 1.9f, -2.8f, 2.2f), (-10, -1.1f, 10, -0.8f), (1, -1, 1.3f, 1)]);
            _navigator.SetObstacle(1, new(new(-4, 1, 1.35f), new(2.4f, 2, 1.1f), 0));
            _swings.Clear();
            EntityId target = CreateAt(0, 0);
            CreateAt(-4, 0);
            EntityId body = CreateAt(-8, 0);
            _world.Attach(body, new AttackOrder(target));
            Run(LeastSeconds + (step / (float)TicksPerSecond));
            Assert.IsFalse(_swings.ContainsKey(body));

            _navigator.RemoveObstacle(1);
            for (int left = 8 * TicksPerSecond; left > 0 && !_swings.ContainsKey(body); left--)
            {
                Run(1f / TicksPerSecond);
            }

            Assert.IsTrue(_swings.ContainsKey(body), $"Step {step}: {PositionOf(body)}");
        }
    }

    [TestMethod]
    [DataRow(null, false)]
    [DataRow(0f, false)]
    [DataRow(2f, true, DisplayName = "after 2 seconds, and the target is removed")]
    public void WhoeverFindsNoPlaceStandsBetweenOthersAfterAWhileAndStrikes(float? seconds, bool isTargetRemoved)
    {
        EntityId target = CreateAt(0, 0);
        List<EntityId> attackers = [];
        for (int index = 0; index < 16; index++)
        {
            (float sin, float cos) = MathF.SinCos(MathF.Tau * index / 16);
            EntityId attacker = CreateAt(5 * sin, 5 * cos);
            _world.Attach(attacker, new MakeWay());
            _world.Attach(attacker, new ApproachStyle { OverlapAfterSeconds = seconds });
            _world.Attach(attacker, new AttackOrder(target));
            attackers.Add(attacker);
        }
        Run(2.4f, isLoaded: true);
        int early = _swings.Count;
        Run(5, isLoaded: true);

        Assert.AreEqual(seconds is not null, _swings.Count == attackers.Count, $"{_swings.Count}");
        Assert.AreEqual(seconds == 0, early == attackers.Count, $"{early}");
        float nearest = attackers.Min(one => attackers.Where(other => other != one).Min(other => Vector3.Distance(PositionOf(one), PositionOf(other))));
        Assert.IsGreaterThan(0.3f, nearest);

        if (isTargetRemoved)
        {
            _world.Remove(target);
        }
        List<EntityId> rules = [];
        foreach (EntityId attacker in attackers)
        {
            _world.View.FindRules(attacker, rules);
            foreach (EntityId order in rules.Where(rule => _world.View.GetParameters(rule) is AttackOrder))
            {
                _world.End(order);
            }
            rules.Clear();
        }
        Run(5, isLoaded: true);
        AssertThatNobodyOverlaps([.. attackers]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "with a thin wall between them, near enough to strike")]
    public void WhoeverHasNoWayToATargetWithoutFreePlacesStopsLookingForOne(bool isNear)
    {
        (_navigator, _world) = CreateWorld([isNear ? (0.5f, -10, 0.6f, 10) : (5, -10, 5.3f, 10)]);
        EntityId target = CreateAt(0, 0);
        for (int index = 0; index < 14; index++)
        {
            (float sin, float cos) = MathF.SinCos(MathF.Tau * index / 14);
            _world.Attach(isNear ? CreateAt(-3 - (index / 7), ((index % 7) - 3) * 1.2f) : CreateAt(4 * sin, 4 * cos), new AttackOrder(target));
        }
        Run(8);
        EntityId cutOff = CreateAt(isNear ? 1.3f : 8, 0);
        _world.Attach(cutOff, new ApproachStyle { OverlapAfterSeconds = 0 });
        int searches = _navigator.Searches;
        EntityId order = _world.Attach(cutOff, new AttackOrder(target));
        Run(4);

        Assert.IsLessThanOrEqualTo(4, _navigator.Searches - searches);
        Assert.IsFalse(_world.Exists(order));
    }

    [TestMethod]
    public void WhoeverHasToGoAroundTheTargetToTheirPlaceKeepsItOnTheWay()
    {
        // The target stands in a doorway, and there is room for seven.
        (_navigator, _world) = CreateWorld([(-0.1f, -6, 0.1f, -0.7f), (-0.1f, 0.7f, 0.1f, 6)]);
        EntityId target = CreateAt(0, 0);
        foreach (int index in Enumerable.Range(0, 8))
        {
            _world.Attach(CreateAt(-4 - (index / 4), ((index % 4) - 1.5f) * 1.2f), new AttackOrder(target));
        }
        Run(9, isLoaded: true);

        Assert.HasCount(7, _swings);
    }

    [TestMethod]
    public void WhoeverWaitedNearKeepsTheirPlaceOnceTheTargetHasComeIntoTheirReach()
    {
        _attackLimit = 1;
        EntityId target = CreateAt(0, 0);
        EntityId first = CreateAt(2.5f, 0);
        _world.Attach(first, new Approach(target, 3, 3) { TakesPlace = false });
        Run(1);
        EntityId waits = CreateAt(-9, 0);
        _world.Attach(waits, new Approach(target, 3, 3) { TakesPlace = false });
        Run(4);
        _world.PutBodies([new(target, At(PositionOf(waits).X + 2.8f, 0))]);
        Run(0.3f);
        _world.Remove(first);
        Run(3);

        Assert.AreEqual(BodyBlocking.KeepsPlace, Assert.ContainsSingle(_world.View.GetClaimValues(waits, _orders.Blocking).ToArray()));
    }

    [TestMethod]
    public void PlacesInADenseCrowdComeToThoseInFrontAndStayThere()
    {
        EntityId target = CreateAt(0, 0);
        List<EntityId> attackers = [];
        for (int row = 5; row >= 0; row--)
        {
            for (int column = -2; column <= 2; column++)
            {
                attackers.Add(CreateAt(-3 - row, column));
            }
        }
        foreach (EntityId attacker in attackers)
        {
            _world.Attach(attacker, new AttackOrder(target));
        }
        // Everybody asks once before the first can strike.
        Run(8);
        EntityId[] early = [.. attackers.Where(HasPlace)];
        Run(8);

        Assert.IsGreaterThan(5, early.Length);
        Assert.AreSequenceEqual(early, attackers.Where(HasPlace));
        // The last three rows set out first.
        Assert.IsEmpty(early.Intersect(attackers.Take(15)));

        bool HasPlace(EntityId who) => ActorOrders.TryGetApproach(_world.View, who, out CurrentApproach approach) && approach.Place is not null;
    }

    [TestMethod]
    public void AttackerGivesRoomOnceTheGroundBesideThemHasOpened()
    {
        (_navigator, _world) = CreateWorld([(-10, 0.9f, 10, 1.2f), (-10, -1.2f, 10, -0.9f), (1, -1, 1.3f, 1)]);
        _navigator.SetObstacle(1, new(new(-1, 1, 0.8f), new(4, 2, 0.2f), 0));
        _navigator.SetObstacle(2, new(new(-1, 1, -0.8f), new(4, 2, 0.2f), 0));
        EntityId target = CreateAt(0, 0);
        _world.Attach(CreateAt(-1.6f, 0), new AttackOrder(target));
        Run(2, isLoaded: true);
        EntityId second = CreateAt(-6, 0);
        _world.Attach(second, new AttackOrder(target));
        Run(4, isLoaded: true);
        Assert.IsFalse(_swings.ContainsKey(second));

        _navigator.RemoveObstacle(1);
        _navigator.RemoveObstacle(2);
        Run(6, isLoaded: true);

        Assert.IsTrue(_swings.ContainsKey(second), $"{PositionOf(second)}");
    }

    [TestMethod]
    public void AttackerGivesRoomOnceTheTargetHasComeToAWiderPlace()
    {
        // Two corridors, where one fits in the first and two in the second.
        (_navigator, _world) = CreateWorld([
            (-8, 0.8f, 10, 1.1f), (-8, -1.1f, 10, -0.8f), (1, -1, 1.3f, 1),
            (-8, 5.9f, 10, 6.2f), (-8, 3.8f, 10, 4.1f), (1, 4, 1.3f, 6)]);
        EntityId target = CreateAt(0, 0);
        _world.Attach(CreateAt(-1.6f, 0), new AttackOrder(target));
        Run(2, isLoaded: true);
        EntityId second = CreateAt(-9, 2.5f);
        _world.Attach(second, new AttackOrder(target));
        Run(4, isLoaded: true);
        Assert.IsFalse(_swings.ContainsKey(second));

        _world.PutBodies([new(target, At(0, 5))]);
        Run(12, isLoaded: true);

        Assert.IsTrue(_swings.ContainsKey(second), $"{PositionOf(second)}");
    }

    [TestMethod]
    public void AttackerInWhosePlaceSomebodyComesToStandGoesToAnotherAtOnce()
    {
        EntityId target = CreateAt(0, 0);
        EntityId body = CreateAt(-8, 0);
        _world.Attach(body, new AttackOrder(target));
        Run(0.5f, isLoaded: true);

        CreateAt(-Reach, 0);
        Run(3.5f, isLoaded: true);

        Assert.IsTrue(_swings.ContainsKey(body), $"{PositionOf(body)}");
    }

    [TestMethod]
    public void AttackerWhoStandsBesideTheLastGapTakesIt()
    {
        EntityId target = CreateAt(0, 0);
        PlaceAround place = new(0, Reach, 0.43f);
        float width = place.GetAngleTo(place)!.Value;
        // The third one stands 2 cm beside the middle of a gap that is as wide as one place.
        foreach (float turn in (float[])[0, 2 * width, width + 0.012f])
        {
            _world.Attach(CreateAt(Reach * MathF.Sin(turn), Reach * MathF.Cos(turn)), new AttackOrder(target));
            Run(1);
        }

        Assert.HasCount(3, _swings);
    }

    [TestMethod]
    public void AttackersWhoComeInRowsAllStrikeSoon()
    {
        EntityId target = CreateAt(0, 0);
        foreach (int index in Enumerable.Range(0, 8))
        {
            _world.Attach(CreateAt(-6 - (index / 4), index % 4 - 1.5f), new AttackOrder(target));
        }
        Run(4.5f, isLoaded: true);

        Assert.HasCount(8, _swings);
    }
}
