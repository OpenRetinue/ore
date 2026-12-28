// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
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
    [DataRow(null)]
    [DataRow(3f, DisplayName = "They push each other out of the distance at which they claim")]
    public void AttackersWhoPassThroughEachOtherStandInPlacesOfTheirOwn(float? claimDistance)
    {
        (_navigator, _world) = CreateWorld([(-10, 0.8f, 10, 1.1f), (-10, -1.1f, 10, -0.8f), (1, -1, 1.3f, 1)]);
        EntityId target = CreateAt(0, 0);
        EntityId[] attackers = [CreateAt(-6, 0), CreateAt(-7.5f, 0), CreateAt(-9, 0)];
        _pack.UnionWith([CreateAt(-4, 0), .. attackers]);
        foreach (EntityId attacker in attackers)
        {
            _world.Attach(attacker, new ApproachStyle { ClaimDistance = claimDistance });
            _world.Attach(attacker, new AttackOrder(target));
        }
        Run(8, isLoaded: true);
        int searches = _navigator.Searches;
        Run(7, isLoaded: true);

        Assert.IsTrue(attackers.Any(_swings.ContainsKey));
        AssertThatNobodyOverlaps([.. _bodies]);
        Assert.AreEqual(searches, _navigator.Searches);
    }

    [TestMethod]
    public void ShootersWhoPassThroughEachOtherDoNotStopInEachOther()
    {
        EntityId target = CreateAt(5, 0);
        EntityId[] shooters = [CreateAt(-5, 0), CreateAt(-5.9f, 0), CreateAt(-6.8f, 0)];
        _pack.UnionWith(shooters);
        foreach (EntityId shooter in shooters)
        {
            _world.Attach(shooter, new Approach(target, 5, 4) { TakesPlace = false });
        }
        Run(6, isLoaded: true);

        Assert.IsTrue(shooters.All(shooter => PositionOf(shooter).X > -1.5f));
        AssertThatNobodyOverlaps(shooters);
    }

    [TestMethod]
    [DataRow(5, 0)]
    [DataRow(-5.2f, 0)]
    [DataRow(-5, 0.2f)]
    public void ThoseWhoPassThroughEachOtherDoNotStopInEachOther(float x, float z)
    {
        EntityId[] walkers = [CreateAt(-5, 0), CreateAt(x, z), CreateAt(0, 5)];
        _pack.UnionWith(walkers);
        foreach (EntityId walker in walkers)
        {
            Give(walker, new MoveTo(new Walk(At(0, 0), 3)));
        }
        Run(12, isLoaded: true);

        AssertThatNobodyOverlaps(walkers);
    }

    [TestMethod]
    public void WhoeverPassesThroughOthersStopsBesideSomebodyWhoKeepsTheirPlace()
    {
        EntityId idle = CreateAt(3, 0);
        EntityId walker = CreateAt(-3, 0);
        _pack.UnionWith([idle, walker]);
        Give(walker, new MoveTo(new Walk(At(3, 0), 3)) { NearEnough = 1 });
        Run(6, isLoaded: true);

        Assert.IsFalse(_told.Any(static told => told.StartsWith("Failed", StringComparison.Ordinal)), string.Join(',', _told));
        Assert.AreEqual(At(3, 0).Position, PositionOf(idle));
        float apart = Vector3.Distance(PositionOf(walker) with { Y = 0 }, PositionOf(idle));
        Assert.IsTrue(apart is > 0.75f and < 1.1f, $"{apart}");
    }

    [TestMethod]
    public void WhoeverPassesThroughOthersStillPushesThemFromWhereTheWalkEnds()
    {
        EntityId idle = CreateAt(3, 0);
        _world.Attach(idle, new MakeWay());
        EntityId walker = CreateAt(-3, 0);
        _pack.UnionWith([idle, walker]);
        _world.Attach(walker, new Walk(At(3, 0), speed: 3) { GoalPushRange = 1 });
        Run(5, isLoaded: true);

        Assert.IsGreaterThan(0.1f, Vector3.Distance(At(3, 0).Position, PositionOf(idle)));
    }

    [TestMethod]
    public void WhoeverPassesThroughOthersSeesWhoStandsAtAnotherEndBeforeChoosingIt()
    {
        EntityId target = CreateAt(5, 0);
        EntityId shooter = CreateAt(-5, 0);
        _pack.UnionWith([shooter, CreateAt(0.02f, 0), CreateAt(0.1f, 0.95f), CreateAt(0.1f, -0.95f)]);
        _world.Attach(shooter, new Approach(target, 5, 4) { TakesPlace = false });
        int searches = _navigator.Searches;
        Run(3);

        Assert.IsLessThanOrEqualTo(5.06f, Vector3.Distance(PositionOf(shooter), PositionOf(target)));
        AssertThatNobodyOverlaps([.. _bodies]);
        Assert.AreEqual(0, _navigator.Searches - searches);
    }
}
