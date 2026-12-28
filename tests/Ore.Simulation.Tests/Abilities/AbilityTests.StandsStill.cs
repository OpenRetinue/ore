// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    private const string Bite = """
        "id": "bite", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "standsStill": true, "windUp": 0.4, "recovery": 0.6, "repeats": true,
        "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }]
        """;

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhoeverStandsStillGoesAfterTheTargetOnlyBetweenTheBlows(bool standsStill)
    {
        Start(enemyAt: 4, standsStill ? Bite : Bite.Replace("\"standsStill\": true, ", "", StringComparison.Ordinal));
        Use("bite");
        Run(3);
        WalkAway(_enemy, speed: 1);

        (float during, float between) = MeasureSteps(80);

        Assert.IsGreaterThan(2, _told.Count(static told => told == "used bite"));
        if (standsStill)
        {
            Assert.IsGreaterThan(2, between);
            Assert.AreEqual(0, during, 0.001f);
        }
        else
        {
            Assert.IsGreaterThan(1, during);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void NewOrderMovesWhoeverStandsStillInTheRecovery(bool isAWalk)
    {
        Start(enemyAt: 1.5f, Bite);
        EntityId other = Create(-8);
        Use("bite");
        RunUntil("used bite");
        if (isAWalk)
        {
            Walk();
        }
        else
        {
            _world.Attach(_user, Simulation.Abilities.Abilities.MakeOrder(Find("bite"), new(other)));
        }

        (float during, _) = MeasureSteps(5);

        Assert.IsGreaterThan(0.5f, during);
        Assert.DoesNotContain("ended bite: Cancelled", _told);
    }

    [TestMethod]
    public void WhoeverStandsStillKeepsTheirTurnWhileTheTargetWalksOn()
    {
        _attackLimit = 1;
        Start(enemyAt: 2, Bite, Blow);
        EntityId next = Create(4);
        Use("bite");
        RunUntil("started bite");
        Assert.IsNull(_abilities.Use(_world, next, Find("blow"), new(_enemy)));
        WalkAway(_enemy, speed: 1);
        Run(40);

        Assert.IsGreaterThan(1, _told.Count(static told => told == "started bite"));
        Assert.DoesNotContain("started blow", _told);
    }

    [TestMethod]
    public void WhoeverStandsStillComesSoNearFirstThatTheBlowLandsOnATargetThatWalks()
    {
        _spareRange = 0.3f;
        Start(enemyAt: 4, Bite);
        Use("bite");
        WalkAway(_enemy, speed: 1.5f);
        Run(90);

        int started = _told.Count(static told => told == "started bite");
        Assert.IsGreaterThan(3, started);
        Assert.IsGreaterThanOrEqualTo(started - 1, _told.Count(static told => told == "used bite"));
    }

    // Its cooldown lasts beyond the look at which they give up to come nearer.
    [TestMethod]
    public void NextBlowAtATargetThatTheyCannotGainOnComesAfterItsCooldown()
    {
        _spareRange = 0.3f;
        Start(enemyAt: 0.85f, Bite + ", \"cooldown\": { \"seconds\": 2.5 }");
        Use("bite");
        RunUntil("ended bite: Finished");
        WalkAway(_enemy, speed: 3);
        Run(30);

        Assert.AreEqual(2, _told.Count(static told => told == "started bite"), string.Join(", ", _told));
    }

    [TestMethod]
    public void WhoeverStandsStillStrikesAllTheSameAtATargetThatTheyCannotGainOn()
    {
        _spareRange = 0.3f;
        Start(enemyAt: 1.5f, Bite);
        WalkAway(_enemy, speed: 2.9f);
        Run(1);
        Use("bite");
        Run(15);

        Assert.Contains("started bite", _told);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void MissIsServedOutAndThenTheOrderGoesOn(bool isServedOut)
    {
        string more = "\"repeats\": true, \"costs\": { \"mana\": 5 }, \"cooldown\": { \"seconds\": 0.1 },";
        Start(enemyAt: 1.5f, Bite.Replace("\"repeats\": true,", isServedOut ? more + " \"missEnds\": false," : more, StringComparison.Ordinal));
        Use("bite");
        RunUntil("started bite");
        double mana = View.Get(_user, _mana);
        _world.PutBodies([new BodyPlacement(_enemy, new NavigationPlace(new Vector3(6, 0, 0)))]);
        Run(6);

        Assert.AreEqual(isServedOut, _told.Contains("missed bite: abilities:too_far"));
        Assert.AreEqual(isServedOut, Has(_user, typeof(AbilityAction)));
        Assert.AreEqual(isServedOut, View.GetPlace(_user).Position.X < 0.1f);
        Assert.DoesNotContain("used bite", _told);
        Assert.AreEqual(mana, View.Get(_user, _mana));
        RunUntil("used bite");
    }

    [TestMethod]
    public void NobodySlidesWithTheAttackBehindAnAbilityThatStandsStill()
    {
        Start(enemyAt: 1.9f, Blow, Bite.Replace("\"takesPlace\": true, ", "", StringComparison.Ordinal).Replace("0.4", "1", StringComparison.Ordinal));
        Use("blow");
        RunUntil("ended blow: Finished");
        _world.Attach(new Attach(_user, Simulation.Abilities.Abilities.MakeOrder(Find("bite"), new(_enemy)) with { IsAutocast = true, InPlace = true }) { Placing = Placing.InFront });
        WalkAway(_enemy, speed: 1);
        RunUntil("started bite");

        (float during, _) = MeasureSteps(8);

        Assert.AreEqual(0, during, 0.001f);
        Run(20);
        Assert.IsGreaterThan(1, View.GetPlace(_user).Position.X);
    }

    private void WalkAway(EntityId who, float speed) => _world.Attach(who, new MoveTo(new Walk(new NavigationPlace(new Vector3(18, 0, 0)), speed)));

    /// <summary>How far the user goes during their blows, and how far apart from them.</summary>
    private (float During, float Between) MeasureSteps(int steps)
    {
        (float during, float between) = (0, 0);
        for (; steps > 0; steps--)
        {
            bool isAtWork = Has(_user, typeof(AbilityAction));
            Vector3 before = View.GetPlace(_user).Position;
            Run(1);
            float meters = Vector3.Distance(before, View.GetPlace(_user).Position);
            if (isAtWork)
            {
                during += meters;
            }
            else
            {
                between += meters;
            }
        }
        return (during, between);
    }
}
