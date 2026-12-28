// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Orders;

public sealed partial class OrderedWalkTests
{
    [TestMethod]
    public void AttackerOfABoxGoesToASideWhereNobodyStandsInTheWay()
    {
        EntityId box = _world.Create(new NewEntity { States = [_life.WithValue(10)], Volume = new Volume(VolumeShape.Box(new(0.8f, 2, 0.6f)), new Vector3(0, 1, 0)) });
        // Between the two is a place at which nobody stands, and no room for a body.
        CreateAt(-0.34f, -1.7f);
        CreateAt(0.48f, -1.67f);
        EntityId body = CreateAt(0.1f, -5);
        _world.Attach(body, new AttackOrder(box));
        Run(5);

        Assert.IsTrue(_swings.ContainsKey(body), $"{PositionOf(body)}");
    }

    [TestMethod]
    public void AttackerOfAWideBoxThatStandsOnNoGroundGoesToItsEdge()
    {
        (_navigator, _world) = CreateWorld([(-4.5f, -4.5f, 4.5f, 4.5f)]);
        EntityId box = _world.Create(new NewEntity { States = [_life.WithValue(10)], Volume = new Volume(VolumeShape.Box(new(10, 1, 10)), new Vector3(0, 0.5f, 0)) });
        EntityId body = CreateAt(0, -9);
        _world.Attach(body, new AttackOrder(box));
        Run(5);

        Assert.IsTrue(_swings.ContainsKey(body), $"{PositionOf(body)}");
    }

    [TestMethod]
    public void AttackerOfABoxWhoFindsAllPlacesTakenKeepsNoPlaceWhileTheyWait()
    {
        EntityId box = _world.Create(new NewEntity { States = [_life.WithValue(10)], Volume = new Volume(VolumeShape.Box(new(0.8f, 2, 0.6f)), new Vector3(0, 1, 0)) });
        EntityId body = CreateAt(0, -3);
        _world.Attach(body, new AttackOrder(box));
        Run(2);
        Assert.IsTrue(_swings.ContainsKey(body));
        Assert.IsTrue(KeepsPlace());

        _world.PutBodies([new(body, At(0, -6))]);
        for (int index = 0; index < 10; index++)
        {
            (float z, float x) = MathF.SinCos(index * MathF.Tau / 10);
            CreateAt(1.4f * x, 1.4f * z);
        }
        Run(2, isLoaded: true);
        _swings.Clear();
        Run(1);
        Assert.IsFalse(_swings.ContainsKey(body));
        Assert.AreEqual(-6, PositionOf(body).Z, 0.1f);
        Assert.IsFalse(KeepsPlace());

        bool KeepsPlace() => _movement.Blocking is { } kind && _world.View.GetClaimValues(body, kind).Contains(BodyBlocking.KeepsPlace);
    }

    [TestMethod]
    public void AttackerOfABoxGoesToAnotherSideWhenTheNearestIsShutOff()
    {
        // Before the box is a short corridor, and somebody stands in each of its ends.
        (_navigator, _world) = CreateWorld([(-1.1f, -3, -0.8f, -0.5f), (0.8f, -3, 1.1f, -0.5f)]);
        EntityId box = _world.Create(new NewEntity { States = [_life.WithValue(10)], Volume = new Volume(VolumeShape.Box(new(0.8f, 2, 0.6f)), new Vector3(0, 1, 0)) });
        CreateAt(0, -2.6f);
        CreateAt(0, -0.35f);
        EntityId body = CreateAt(0, -6);
        _world.Attach(body, new AttackOrder(box));
        Run(15);

        Assert.IsTrue(_swings.ContainsKey(body), $"{PositionOf(body)}");
    }
}
