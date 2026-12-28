// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Orders;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    [TestMethod]
    public void AUseInPlaceIsRefusedOutOfReachAndTheWalkGoesOnUntilAHeldButtonFindsTheTargetInReach()
    {
        Start(enemyAt: 5, Blow);
        PlayerOrders orders = new();
        orders.Begin(_world);
        Walk();
        _world.Land();
        OrderReply first = Order(orders, "blow", new(_enemy));
        OrderReply second = Order(orders, "blow", new(_enemy), OrderPress.Held);

        Assert.AreEqual((AbilityReasons.TooFar, false, true), (first.Refusal!.Kind, first.IsRepeated, second.IsRepeated));
        Assert.IsTrue(View.TryGetWalk(_user, out _));

        _world.PutBodies([new(_enemy, new NavigationPlace(View.GetPlace(_user).Position + new Vector3(1.5f, 0, 0)))]);
        _world.Step();

        Assert.IsNull(Order(orders, "blow", new(_enemy), OrderPress.Held).Refusal);
        Assert.IsFalse(View.TryGetWalk(_user, out _));
    }

    [TestMethod]
    public void AHeldButtonWhosePointMovesBreaksOffNoUse()
    {
        Start(enemyAt: 5, """ "id": "comet", "targets": "point", "range": { "most": 15 }, "windUp": 1, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        PlayerOrders orders = new();
        orders.Begin(_world);
        for (int step = 0; step < 35; step++)
        {
            Order(orders, "comet", new(new NavigationPlace(new Vector3(3, 0, step * 0.1f))), step == 0 ? OrderPress.Pressed : OrderPress.Held);
            _world.Step();
            _world.Events.Deliver();
        }

        Assert.AreEqual(3, _told.Count(static told => told == "used comet"), string.Join(", ", _told));
        Assert.DoesNotContain("ended comet: Cancelled", _told);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhoeverStrikesInPlaceKeepsItUntilTheOrderEndsAndFollowsNobody(bool stepsBack)
    {
        Start(enemyAt: 1.5f, Blow);
        Assert.IsNull(_abilities.UseOrder.Give(_world, _user, new AbilityOrder(Find("blow"), new(_enemy)) { InPlace = true }, out _));
        RunUntil("used blow");
        Assert.IsTrue(View.KeepsPlace(_user));

        if (stepsBack)
        {
            _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(6, 0, 0)))]);
            RunUntil("refused blow: abilities:too_far");
        }
        else
        {
            Strike(_user, _enemy, harm: 1000);
        }
        Run(5);

        Assert.AreEqual(Vector3.Zero, View.GetPlace(_user).Position with { Y = 0 });
        Assert.IsTrue(View.GetClaims(_user, _abilities.Options.Orders.Blocking).IsEmpty);
    }

    [TestMethod]
    public void AShotInADirectionFliesPastThePointAndItsRange()
    {
        Start(enemyAt: 9, """
            "id": "dart", "targets": ["enemy", "direction"], "range": { "least": 2, "most": 4 },
            "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "strike": { "harm": [{ "least": 10 }] } }]
            """);
        Assert.IsNull(_abilities.Use(_world, _user, Find("dart"), new(new NavigationPlace(new Vector3(0.3f, 0, 0))), isOnce: true));
        Run(15);

        Assert.AreEqual((90d, 0f), (EnemyLife, View.GetPlace(_user).Position.X));
    }

    [TestMethod]
    [DataRow(1.5f, 0f, 90)]
    [DataRow(1.5f, 0.6f, 90)]
    [DataRow(1f, 1.2f, 100)]
    [DataRow(-1.5f, 0f, 100)]
    [DataRow(3f, 0f, 100)]
    public void ABlowInADirectionStrikesWhoeverIsThereWhenItLands(float x, float z, double life)
    {
        Start(enemyAt: 8, Blow.Replace("\"enemy\"", "[\"enemy\", \"direction\"]", StringComparison.Ordinal));
        Assert.IsNull(_abilities.Use(_world, _user, Find("blow"), new(new NavigationPlace(new Vector3(6, 0, 0))), isOnce: true));
        RunUntil("started blow");
        _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(x, 0, z)))]);
        RunUntil("ended blow: Finished");

        Assert.AreEqual((life, 0f), (EnemyLife, View.GetPlace(_user).Position.X));
        Assert.Contains("used blow", _told);
    }

    [TestMethod]
    public void NoReactionGoesInADirectionByItself()
    {
        Start(enemyAt: 2, """ "id": "echo", "on": "strikes", "targets": ["enemy", "direction"], "range": { "most": 15 }, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        Strike(_enemy, _user, harm: 1000);
        Run(3);

        Assert.DoesNotContain("used echo", _told);
    }

    [TestMethod]
    public void WhoeverWalkedUpToATargetCanGoOnInPlace()
    {
        Start(enemyAt: 5, Blow);
        Assert.IsNull(Use("blow"));
        RunUntil("used blow");

        Assert.IsNull(_abilities.UseOrder.Check(View, _user, new AbilityOrder(Find("blow"), new(_enemy)) { InPlace = true }));
    }
}
