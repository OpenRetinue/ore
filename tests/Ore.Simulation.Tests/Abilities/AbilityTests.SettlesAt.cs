// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string LongDraw = """
        "id": "arrow", "targets": "enemy", "range": { "most": 5 }, "needsSight": true, "windUp": 1, "do": [{ "shoot": { "what": "ball" } }],
        "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }]
        """;

    [TestMethod]
    public void AShotLeavesAlsoIfTheTargetHasWalkedOutOfRange()
    {
        Start(enemyAt: 5.7f, SettlesAt(0, LongDraw));
        WalkAway(_enemy, speed: 2);
        Use("arrow");
        RunUntil("harmed by arrow");

        Assert.DoesNotContain("ended arrow: Failed", _told);
        Assert.IsGreaterThan(5 + 0.8f + 0.8f, View.GetPlace(_enemy).Position.X - View.GetPlace(_user).Position.X);
    }

    [TestMethod]
    public void AShotLeavesAlsoIfTheTargetIsBehindAWallByThenAndStrikesIt()
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        Start(enemyAt: 5, SettlesAt(0, LongDraw));
        Use("arrow", isOnce: true);
        RunUntil("started arrow");
        solids.Set(7, new BoxShape(new(0.2f, 20, 3), Quaternion.Identity), new(3, 0, 0));
        RunUntil("ended arrow: Finished");
        Run(5);

        Assert.Contains("used arrow", _told);
        Assert.AreEqual(100, EnemyLife);
    }

    [TestMethod]
    [DataRow(0, 18, 0, DisplayName = "Away")]
    [DataRow(0, 4, 18, DisplayName = "Across")]
    [DataRow(0.5f, 18, 0, DisplayName = "Away, settled halfway")]
    public void WhoeverStandsStillLooksNoFartherAheadThanToWhereTheReachSettles(float share, float toX, float toZ)
    {
        _spareRange = 0.3f;
        Start(enemyAt: 4, SettlesAt(share, Bite.Replace("0.4", "0.8", StringComparison.Ordinal)));
        Use("bite");
        _world.Attach(_enemy, new MoveTo(new Walk(new NavigationPlace(new Vector3(toX, 0, toZ)), 1.5f)));
        int steps = 0;
        while (!_told.Contains("started bite"))
        {
            Run(1);
            steps += Distance() <= 1 + 0.8f ? 1 : 0;
        }
        Assert.IsTrue(share > 0 || steps <= 3, $"{steps} steps");
        Assert.IsGreaterThan(1.2f, Distance());
        RunUntil("harmed by bite");

        Assert.DoesNotContain("ended bite: Failed", _told);
        Assert.IsGreaterThan(1 + 0.8f + 0.3f, Distance());

        float Distance() => Vector3.Distance(View.GetPlace(_user).Position, View.GetPlace(_enemy).Position);
    }

    // The target leaves between the last look of the approach and the end of the recovery.
    [TestMethod]
    public void NobodyBeginsABlowAtATargetThatHasJustLeft()
    {
        Start(enemyAt: 1.5f, SettlesAt(0, Blow.Replace("\"recovery\": 0.3", "\"recovery\": 0.4", StringComparison.Ordinal)));
        Use("blow");
        RunUntil("used blow");
        Run(3);
        _told.Clear();
        _world.PutBodies([new BodyPlacement(_enemy, new NavigationPlace(new Vector3(8, 0, 0)))]);
        RunUntil("started blow");

        Assert.IsGreaterThan(8 - 1 - 0.8f - 0.8f - 0.1f, View.GetPlace(_user).Position.X);
    }

    [TestMethod]
    [DataRow("start")]
    [DataRow("effect")]
    public void ARunThatEndsBeforeAWallLeadsToNoBlow(string paysAt)
    {
        using BepuSolidGround ground = new();
        SolidObstacles solids = new(ground);
        _physics = new(solids);
        Start(enemyAt: 8, SettlesAt(0, $"{Charge}, \"needsSight\": true, \"paysAt\": \"{paysAt}\""));
        Use("charge");
        Run(3);
        solids.Set(7, new BoxShape(new(0.1f, 20, 3), Quaternion.Identity), new(7.1f, 0, 0));
        Run(15);

        Assert.IsGreaterThan(5, View.GetPlace(_user).Position.X);
        Assert.DoesNotContain("started charge", _told);
        Assert.AreEqual(100, EnemyLife);
        Assert.AreEqual(paysAt == "start" ? 30 : 50, Mana);
    }

    [TestMethod]
    [DataRow(3, true, 4, "ended arrow: Failed")]
    [DataRow(3, false, 9, "missed arrow: abilities:too_far")]
    [DataRow(7, true, 9, "used arrow")]
    public void ReachIsAskedForTheLastTimeWhereItSettles(int leavesAfter, bool missEnds, int by, string told)
    {
        Start(enemyAt: 5, SettlesAt(0.5f, LongDraw) + $", \"costs\": {{ \"mana\": 20 }}, \"missEnds\": {(missEnds ? "true" : "false")}");
        Use("arrow", isOnce: true);
        RunUntil("started arrow");
        Run(leavesAfter);
        _world.PutBodies([new BodyPlacement(_enemy, new NavigationPlace(new Vector3(12, 0, 0)))]);
        int steps = leavesAfter;
        for (; !_told.Contains(told); steps++)
        {
            Run(1);
            Assert.IsLessThan(30, steps, string.Join(", ", _told));
        }

        Assert.AreEqual(by, steps);
        Assert.AreEqual(told == "used arrow" ? 30 : 50, Mana);
    }

    [TestMethod]
    public void AMissInAWindUpOfOneStepIsToldOnce()
    {
        Start(enemyAt: 5, SettlesAt(0.5f, LongDraw.Replace("\"windUp\": 1", "\"windUp\": 0.1", StringComparison.Ordinal)) + ", \"missEnds\": false");
        Use("arrow", isOnce: true);
        _world.PutBodies([new BodyPlacement(_enemy, new NavigationPlace(new Vector3(12, 0, 0)))]);
        Run(2);

        AssertTold("started arrow", "missed arrow: abilities:too_far", "ended arrow: Failed");
    }

    [TestMethod]
    public void ABlowWhoseReachHasSettledCanStillBeDodged()
    {
        _steps = new BlowSteps([new AvoidanceStep { Kind = new("dodge"), End = BlowEnd.Dodged, Chance = Formula.FromNumber(1) }]);
        Start(enemyAt: 1.5f, SettlesAt(0, Blow));
        Use("blow");
        RunUntil("used blow");
        Run(1);

        Assert.AreEqual(100, EnemyLife);
    }

    private static string SettlesAt(float share, string ability) =>
        ability.Replace("\"range\": { ", string.Create(CultureInfo.InvariantCulture, $"\"range\": {{ \"settlesAt\": {share}, "), StringComparison.Ordinal);
}
