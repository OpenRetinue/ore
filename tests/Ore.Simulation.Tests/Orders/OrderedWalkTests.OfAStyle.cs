// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content.Formulas;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Orders;

/// <content>How somebody comes up to a target at a run.</content>
public sealed partial class OrderedWalkTests
{
    [TestMethod]
    public void WhoeverRunsRunsOnThoughTheTargetGetsAwayUntilTheNextOrder()
    {
        EntityId body = CreateAt(-8, 0);
        EntityId target = CreateAt(-1, 0);
        _world.Attach(body, new ApproachStyle { RunsWithin = 8, RunSpeed = Formula.FromNumber(6) });
        _world.Step();
        EntityId order = _world.Attach(body, new AttackOrder(target));
        Run(0.4f);
        Assert.AreEqual(6, SpeedOf(body));

        _world.PutBodies([new(target, new(PositionOf(body) + new Vector3(12, 0, 0)))]);
        float before = PositionOf(body).X;
        Run(0.5f);
        Assert.AreEqual(6, SpeedOf(body));
        Assert.AreEqual(3, PositionOf(body).X - before, 0.35f);

        _world.End(order);
        _world.PutBodies([new(body, At(-8, 0)), new(target, At(4, 0))]);
        _world.Step();
        _world.Attach(body, new AttackOrder(target));
        Run(1);
        Assert.AreEqual(3, SpeedOf(body));
        Run(1);
        Assert.AreEqual(6, SpeedOf(body));
    }

    private float SpeedOf(EntityId body) => _world.View.TryGetWalk(body, out CurrentWalk walk) ? walk.Speed : 0;
}
