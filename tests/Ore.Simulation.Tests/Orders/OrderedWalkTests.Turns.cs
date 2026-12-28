// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Tests;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Orders;

public sealed partial class OrderedWalkTests
{
    [TestMethod]
    public void WhoeverIsBeyondTheLimitOfAttackersDoesNotOverlapAnybody()
    {
        _attackLimit = 3;
        EntityId target = CreateAt(0, 0);
        for (int index = 0; index < 6; index++)
        {
            EntityId attacker = CreateAt(-4, index - 2.5f);
            _world.Attach(attacker, new ApproachStyle { OverlapAfterSeconds = 0 });
            _world.Attach(attacker, new AttackOrder(target));
        }
        Run(6, isLoaded: true);

        Assert.HasCount(3, _swings);
        AssertThatNobodyOverlaps([.. _bodies]);
    }

    [TestMethod]
    [DataRow(null, true)]
    [DataRow(100f, false, DisplayName = "claimed as they set out")]
    public void WhoeverComesNearFirstGetsTheTurnAndNotWhoeverSetsOutFirst(float? claimDistance, bool isNearFirst)
    {
        _attackLimit = 1;
        EntityId target = CreateAt(0, 0);
        EntityId far = CreateAt(-9, 0);
        EntityId near = CreateAt(-5, 1.5f);
        foreach (EntityId attacker in (EntityId[])[far, near])
        {
            _world.Attach(attacker, new ApproachStyle { ClaimDistance = claimDistance });
            _world.Attach(attacker, new AttackOrder(target));
        }
        Run(6, isLoaded: true);

        Assert.AreEqual(!isNearFirst, _swings.ContainsKey(far));
        Assert.AreEqual(isNearFirst, _swings.ContainsKey(near));
    }

    [TestMethod]
    public void OfTwoWhoComeNearInTheSameStepOneGetsTheTurnAndAFreeTurnGoesToTheNearest()
    {
        _attackLimit = 1;
        EntityId target = CreateAt(0, 0);
        EntityId[] both = [CreateAt(-6, 0), CreateAt(6, 0)];
        foreach (EntityId attacker in both)
        {
            _world.Attach(attacker, new AttackOrder(target));
        }
        Run(4, isLoaded: true);
        EntityId first = _swings.Keys.Single();
        EntityId second = both.Single(one => one != first);
        EntityId nearest = CreateAt(0, 2.4f);
        _world.Attach(nearest, new AttackOrder(target));
        Run(1, isLoaded: true);
        Assert.HasCount(1, _swings);

        _world.Remove(first);
        Run(3, isLoaded: true);

        Assert.IsTrue(_swings.ContainsKey(nearest));
        Assert.IsFalse(_swings.ContainsKey(second));
    }

    [TestMethod]
    public void AFreeTurnIsToldAndNotThatSomebodyNoLongerWaitsForIt()
    {
        _attackLimit = 1;
        EntityId target = CreateAt(0, 0);
        for (int index = 0; index < 4; index++)
        {
            _world.Attach(CreateAt(index - 5, 1.5f), new AttackOrder(target));
        }
        Run(4);
        List<string> released = [];
        _world.Events.Listen<ClaimReleased>(told => released.Add(told.Event.Kind.Name));
        _world.Remove(Assert.ContainsSingle(_swings).Key);
        Run(3);
        _world.Events.Deliver();

        Assert.Contains(_orders.Attackers.Name, released);
        Assert.DoesNotContain("ore:waits-for-turn", released);
    }

    [TestMethod]
    [DataRow(new[] { 1.8f }, true, DisplayName = "a little")]
    [DataRow(new[] { 2.4f, -0.8f, 0.8f, -0.8f, 0.8f }, true, DisplayName = "to and fro across the edge")]
    [DataRow(new[] { 6f }, false, DisplayName = "far")]
    public void WhoeverIsThrownFarGivesTheirTurnBack(float[] throws, bool isKept)
    {
        _attackLimit = 1;
        EntityId target = CreateAt(0, 0);
        EntityId attacker = CreateAt(-1.7f, 0);
        EntityId order = _world.Attach(attacker, new Approach(target, Reach, 3));
        Run(1);
        EntityId waits = CreateAt(2.5f, 0);
        _world.Attach(waits, new Approach(target, Reach, 3));
        Run(1);
        foreach (float distance in throws)
        {
            _world.Attach(attacker, new Fling(distance > 0 ? -MathF.PI / 2 : MathF.PI / 2, Math.Abs(distance), 0.2f));
            Run(0.4f);
            Assert.AreEqual(isKept ? attacker : waits, _world.View.GetClaims(target, _orders.Attackers)[0].Owner);
        }
        Run(4);

        Assert.IsTrue(_world.Exists(order));
        Assert.AreEqual(isKept ? attacker : waits, _world.View.GetClaims(target, _orders.Attackers)[0].Owner);
    }
}
