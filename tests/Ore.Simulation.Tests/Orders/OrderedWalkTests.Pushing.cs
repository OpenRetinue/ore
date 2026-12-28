// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Orders;

public sealed partial class OrderedWalkTests
{
    [TestMethod]
    public void WhoeverFollowsATargetThatWalksOnPushesAsideWhoStandsInTheDoorway()
    {
        (_navigator, _world) = CreateWorld([(-4, -10, -3, -1.4f), (-4, 1.4f, -3, 10)]);
        EntityId left = CreateAt(-3.5f, -0.45f);
        EntityId right = CreateAt(-3.5f, 0.45f);
        _world.Attach(left, new MakeWay());
        _world.Attach(right, new MakeWay());
        EntityId target = CreateAt(-2, 0);
        EntityId follower = CreateAt(-6, 0);
        _world.Attach(target, new Walk(At(9, 0), speed: 1));
        _world.Attach(follower, new Approach(target, 1, 3));

        Run(4, isLoaded: true);

        Assert.IsGreaterThan(1, Vector3.Distance(PositionOf(left), PositionOf(right)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoeverHasPrecedenceByTheGameIsNotHeldUpOnTheWayToAnEnemy(bool hasPrecedence)
    {
        (_navigator, _world) = CreateWorld([(-4, -10, -3, -1), (-4, 1, -3, 10)]);
        _world.Attach(CreateAt(-3.5f, 0), new MakeWay());
        EntityId target = CreateAt(3, 0);
        EntityId attacker = CreateAt(-9, 0);
        _goesFirst = hasPrecedence ? attacker : default;
        _world.Attach(attacker, new AttackOrder(target));

        Run(4, isLoaded: true);

        Assert.AreEqual(hasPrecedence, Vector3.Distance(PositionOf(attacker), PositionOf(target)) <= Reach + 0.3f, $"{PositionOf(attacker)}");
    }

    [TestMethod]
    [DataRow(2.8f, 7.9f, 2.75f, 7.1f)]
    [DataRow(2.75f, 7.6f, 2.4f, 6.9f)]
    public void WalkerGoesAroundThoseWhoStandCloseTogetherAndMayBeMoved(float x, float z, float otherX, float otherZ)
    {
        EntityId[] standing = [CreateAt(x - 5, z - 7), CreateAt(otherX - 5, otherZ - 7), CreateAt(-3.2f, 1.7f)];
        foreach (EntityId one in standing)
        {
            _world.Attach(one, new MakeWay());
        }
        EntityId walker = CreateAt(-3, 0.8f);
        Give(walker, new MoveTo(new Walk(At(3.8f, -0.2f), 5)));

        Run(2, isLoaded: true);

        AssertTold("Finished");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoeverTakesAPlaceAroundATargetPushesThoseWhoStandNearItAndNobodyElse(bool isNear)
    {
        NavigationPlace at = At(isNear ? 1.5f : -3, 0.1f);
        EntityId standing = CreateAt(at.Position.X, at.Position.Z);
        _world.Attach(standing, new MakeWay());
        EntityId target = CreateAt(3, 0);
        _world.Attach(CreateAt(-6, 0), new Approach(target, Reach, 3));

        Run(5, isLoaded: true);

        Assert.AreEqual(isNear, Vector3.Distance(at.Position, PositionOf(standing)) > 0.05f, $"{PositionOf(standing)}");
    }

    [TestMethod]
    public void WhoeverIsRedirectedAgainAndAgainGoesAroundThoseWhoMayBeMovedToo()
    {
        for (int i = -2; i <= 2; i++)
        {
            _world.Attach(CreateAt(-2, 0.9f * i), new MakeWay());
        }
        EntityId walker = CreateAt(-3, 0.1f);
        _world.Attach(walker, new Walk(At(3.8f, 0), 3));
        Run(0.1f);

        for (int turn = 1; turn <= 16; turn++)
        {
            if (_world.View.TryGetWalk(walker, out CurrentWalk walk))
            {
                _world.Request(_movement.Redirect, new WalkRedirect(walker, walk.Walk, At(3.8f, 0.3f * (turn % 2)), 0, 3));
            }
            Run(0.3f, isLoaded: true);
        }

        Assert.IsGreaterThan(0, PositionOf(walker).X, "It is past the row.");
    }

    [TestMethod]
    public void WalkerPushesThroughThoseWhoMayBeMovedWhereNoWayLeadsAround()
    {
        (_navigator, _world) = CreateWorld([(-4, -10, -3, -0.8f), (-4, 0.8f, -3, 10)]);
        EntityId standing = CreateAt(-3.5f, 0);
        _world.Attach(standing, new MakeWay());
        EntityId walker = CreateAt(-9, 0);
        Give(walker, new MoveTo(new Walk(At(3, 0), 3)));

        Run(15, isLoaded: true);

        AssertTold("Finished");
        Assert.AreNotEqual(At(-3.5f, 0).Position, PositionOf(standing));
    }

    [TestMethod]
    [DataRow(0f, 1, DisplayName = "Exactly in the way")]
    [DataRow(0.2f, 1, DisplayName = "To the right of it")]
    [DataRow(-0.2f, -1, DisplayName = "To the left of it")]
    public void WhoeverHasPrecedencePushesWhoStandsInTheWayToTheSide(float z, int side)
    {
        EntityId standing = CreateAt(0, z);
        _world.Attach(standing, new MakeWay());
        EntityId walker = CreateAt(-6, 0);
        Give(walker, new MoveTo(new Walk(At(6, 0), 3) { Precedence = 1 }));

        Run(5, isLoaded: true);

        AssertTold("Finished");
        Assert.IsLessThan(4 * Person.Radius, Vector3.Distance(At(0, z).Position, PositionOf(standing)), $"{PositionOf(standing)}");
        Assert.AreEqual(side, Math.Sign(PositionOf(standing).Z));
    }

    [TestMethod]
    public void WhoeverStandsBetweenAWallAndTheWayIsPushedToTheOtherSide()
    {
        (_navigator, _world) = CreateWorld([(-9, 0.8f, 9, 3)]);
        EntityId standing = CreateAt(0, 0.2f);
        _world.Attach(standing, new MakeWay());
        EntityId walker = CreateAt(-6, 0);
        Give(walker, new MoveTo(new Walk(At(6, 0), 3) { Precedence = 1 }));

        Run(5, isLoaded: true);

        AssertTold("Finished");
        Assert.IsLessThan(4 * Person.Radius, Vector3.Distance(At(0, 0.2f).Position, PositionOf(standing)), $"{PositionOf(standing)}");
        Assert.IsLessThan(0, PositionOf(standing).Z);
    }

    [TestMethod]
    public void WhoeverHasPrecedencePushesWhoStandsInANarrowPassageOutOfIt()
    {
        (_navigator, _world) = CreateWorld([(-4, -10, 0, -0.6f), (-4, 0.6f, 0, 10)]);
        EntityId standing = CreateAt(-3, 0);
        _world.Attach(standing, new MakeWay());
        EntityId walker = CreateAt(-8, 0);
        Give(walker, new MoveTo(new Walk(At(5, 0), 3) { Precedence = 1 }));

        Run(6, isLoaded: true);

        AssertTold("Finished");
        Assert.IsGreaterThan(-Person.Radius, PositionOf(standing).X, $"{PositionOf(standing)}");
    }
}
