// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string LastsLong = """, "lasts": 1, "leaves": { "attach": { "rule": "note" }, "to": "user", "until": "action" }""";

    [TestMethod]
    [DataRow("walk", "")]
    [DataRow("walk", LastsLong)]
    [DataRow("walk", "every")]
    [DataRow("walk in front", "")]
    [DataRow("walk in front", LastsLong)]
    [DataRow("stop", "")]
    [DataRow("stop", LastsLong)]
    public void FromItsShareOfTheWindUpOnAWalkOrAStopWaitsForTheEffect(string order, string with)
    {
        string draw = with == "every" ? LongDraw.Replace("\"what\": \"ball\"", "\"what\": \"ball\", \"count\": 3, \"every\": 0.3", StringComparison.Ordinal) : LongDraw + with;
        Start(enemyAt: 5, draw + ", \"recovery\": 0.5, \"moveEndsUntil\": 0.5");
        Use("arrow", isOnce: true);
        RunUntil("started arrow");
        Run(2);
        GiveInstead(order);
        Run(1);
        AssertTold("started arrow", "ended arrow: Cancelled");

        _world.PutBodies([new BodyPlacement(_user, new NavigationPlace(Vector3.Zero))]);
        GiveInstead("stop");
        Run(1);
        _told.Clear();
        Use("arrow", isOnce: true);
        RunUntil("started arrow");
        Run(4);
        GiveInstead(order);
        Run(3);
        AssertTold("started arrow");
        Assert.AreEqual(0, View.GetPlace(_user).Position.Z, 0.01f);
        RunUntil(with.Length > 0 ? "ended arrow: Cancelled" : "ended arrow: Finished");
        Assert.AreEqual("used arrow", _told[0]);
        Assert.IsLessThan(8, _told.Count);
        Assert.AreEqual(order != "stop", View.GetPlace(_user).Position.Z < -0.2f);
    }

    private void GiveInstead(string order)
    {
        if (order == "stop")
        {
            using PlayerOrders orders = new();
            orders.Begin(_world);
            Assert.IsNull(orders.Give(_abilities.Options.Orders.Stop, _user, default(StopOrder)).Refusal);
        }
        else
        {
            _world.Attach(new Attach(_user, new MoveTo(new Walk(new NavigationPlace(new Vector3(0, 0, -8)), 3))) { Placing = order == "walk" ? Placing.Replace : Placing.InFront });
        }
    }
}
