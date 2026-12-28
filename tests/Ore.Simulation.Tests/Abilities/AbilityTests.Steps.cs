// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

// Orders that follow each other in a line.
public sealed partial class AbilityTests
{
    private const string Finish = """
        "id": "finish", "targets": "enemy", "range": { "most": 8 }, "windUp": 0.2, "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 500 }] } }]
        """;

    [TestMethod]
    public void AStepIsCheckedWhenItsTurnComesAlsoAfterALoad()
    {
        Start(enemyAt: 18, Bolt, Sip);
        AbilityOrder bolt = new(Find("bolt"), new(_enemy)) { InPlace = true };
        Assert.AreEqual(AbilityReasons.TooFar, Give(bolt).Refusal?.Kind);

        Assert.IsNull(GiveWalk(9).Refusal);
        Assert.IsNull(Give(bolt with { IsAdded = true }).Refusal);
        Assert.IsNull(Give(new AbilityOrder(Find("sip"), new(_user)) { IsAdded = true }).Refusal);
        Assert.AreEqual(AbilityReasons.WrongTarget, Give(new AbilityOrder(Find("bolt"), new(_user)) { IsAdded = true }).Refusal?.Kind);
        Assert.AreEqual(50, Mana);
        RunUntil("used sip");

        AssertTold("started bolt", "used bolt", "harmed by bolt", "ended bolt: Finished", "used sip");
    }

    [TestMethod]
    [DataRow(FailedStep.EndsTheLine)]
    [DataRow(FailedStep.IsLeftOut)]
    public void AStepThatFailsEndsThoseAfterItUnlessTheGameLeavesItOut(FailedStep whenAStepFails)
    {
        _orderOptions = _orderOptions with { WhenAStepFails = whenAStepFails };
        Start(enemyAt: 6, Bolt, Sip);
        List<OrderEntry> ended = [];
        using PlayerOrders orders = new(new PlayerOrdersOptions { WhenEnded = ended.Add });
        orders.Begin(_world);
        AbilityOrder bolt = new(Find("bolt"), new(_enemy)) { IsAdded = true };
        long first = orders.Give(_abilities.UseOrder, _user, bolt).Number;
        long second = orders.Give(_abilities.UseOrder, _user, bolt).Number;
        long third = orders.Give(_abilities.UseOrder, _user, new AbilityOrder(Find("sip"), new(_user)) { IsAdded = true }).Number;
        Assert.AreEqual(first + 1, second);
        StepOnly(20);

        bool goesOn = whenAStepFails == FailedStep.IsLeftOut;
        Assert.AreEqual(goesOn, _told.Contains("used sip"));
        (long, EndReason?, string?)[] expected =
        [
            (first, EndReason.Finished, null),
            (second, EndReason.Failed, "abilities:cooling_down"),
            (third, goesOn ? EndReason.Finished : EndReason.Cancelled, goesOn ? null : "ore:step-before-failed"),
        ];
        Assert.AreSequenceEqual(expected.OrderBy(static one => one.Item1), ended.OrderBy(static one => one.Number).Select(static one => (one.Number, one.End, one.WhyKind == default ? null : one.WhyKind.ToString())));
    }

    [TestMethod]
    public void StepsThatEndWithAStopNameNoStepThatFailed()
    {
        Start(enemyAt: 6, Sip);
        List<OrderEntry> ended = [];
        using PlayerOrders orders = new(new PlayerOrdersOptions { WhenEnded = ended.Add });
        orders.Begin(_world);
        AbilityOrder sip = new(Find("sip"), new(_user)) { IsAdded = true };
        orders.Give(_abilities.Options.Orders.Walk, _user, new WalkOrder(new NavigationPlace(new Vector3(3, 0, 0)), 5));
        orders.Give(_abilities.UseOrder, _user, sip);
        orders.Give(_abilities.UseOrder, _user, sip);
        StepOnly(1);
        orders.Give(_abilities.Options.Orders.Stop, _user, default);
        StepOnly(5);

        OrderEntry[] steps = [.. ended.Where(static one => one.Kind == new DefinitionId("abilities:use"))];
        Assert.HasCount(2, steps);
        Assert.IsTrue(steps.All(static one => one.End == EndReason.Cancelled && one.WhyKind == default));
        Assert.DoesNotContain("used sip", _told);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ControlAndAStopEndAllStepsAlsoIfTheGameLeavesOutThoseThatFail(bool isControlled)
    {
        _orderOptions = _orderOptions with { WhenAStepFails = FailedStep.IsLeftOut };
        Start(enemyAt: 6, Sip);
        GiveWalk(8);
        Give(new AbilityOrder(Find("sip"), new(_user)) { IsAdded = true });
        Run(2);

        if (isControlled)
        {
            _world.Attach(new Attach(_user, new Controlled()) { Source = _enemy });
        }
        else
        {
            using PlayerOrders orders = new();
            orders.Begin(_world);
            orders.Give(_abilities.Options.Orders.Stop, _user, default);
        }
        Run(5);

        Assert.IsEmpty(_told);
    }

    [TestMethod]
    [DataRow(true, 0)]
    [DataRow(false, 90)]
    public void AnAttackThatRepeatsGoesOnBeforeAStepAsTheGameSaysAndAStepWhoseTargetIsDeadIsLeftOut(bool repeats, int lifeLeft)
    {
        _orderOptions = _orderOptions with { RepeatsBeforeAStep = repeats };
        Start(enemyAt: 1.5f, Blow, Bolt, Sip);
        Give(new AbilityOrder(Find("blow"), new(_enemy)));
        if (repeats)
        {
            Give(new AbilityOrder(Find("bolt"), new(_enemy)) { IsAdded = true });
        }
        Give(new AbilityOrder(Find("sip"), new(_user)) { IsAdded = true });
        RunUntil("used sip");

        Assert.AreEqual(lifeLeft, EnemyLife);
        Assert.DoesNotContain("started bolt", _told);
    }

    [TestMethod]
    [DataRow(true, 10)]
    [DataRow(false, 1)]
    public void AnAttackPutInFrontOfAWalkGoesOnUntilTheTargetIsDeadIfItSaysSo(bool repeats, int uses)
    {
        Start(enemyAt: 4, Blow);
        GiveWalk(-6);
        Run(3);
        PutBlowInFront(repeats);
        RunUntil("used blow");
        float first = View.GetPlace(_user).Position.X;
        if (repeats)
        {
            Run(12);
            Assert.AreEqual(first, View.GetPlace(_user).Position.X, 0.01f);
            EntityId stun = _world.Attach(_user, new Holds("stunned"));
            Run(3);
            _world.End(stun);
            _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(7, 0, 0)))]);
        }
        Run(150);

        Assert.AreEqual(uses, _told.Count(static told => told == "used blow"));
        Assert.AreEqual(100 - (10 * uses), EnemyLife);
        Assert.AreEqual(-6, View.GetPlace(_user).Position.X, 0.3f);
    }

    [TestMethod]
    public void ANewOrderEndsAnAttackThatRepeatsInFrontAndTheWalkBehindIt()
    {
        Start(enemyAt: 4, Blow, Finish);
        GiveWalk(-6);
        Run(3);
        PutBlowInFront(repeats: true);
        RunUntil("started blow");
        Assert.IsNull(Give(new AbilityOrder(Find("finish"), new(_enemy))).Refusal);
        Run(60);

        Assert.AreEqual(1, _told.Count(static told => told == "used blow"));
        Assert.Contains("used finish", _told);
        Assert.IsGreaterThan(2, View.GetPlace(_user).Position.X);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AStunEndsTheStepsIfTheGameSaysSoAndTheOrderUnderWayGoesOn(bool endsSteps)
    {
        _stunEndsSteps = endsSteps;
        Start(enemyAt: 6, Finish, Sip);
        Give(new AbilityOrder(Find("finish"), new(_enemy)));
        Give(new AbilityOrder(Find("sip"), new(_user)) { IsAdded = true });
        Run(1);
        EntityId stun = _world.Attach(_user, new Holds("stunned"));
        Run(3);
        _world.End(stun);
        Run(10);

        Assert.AreEqual(0, EnemyLife);
        Assert.AreEqual(!endsSteps, _told.Contains("used sip"));
    }

    [TestMethod]
    public void AnOrderThatIsNotAddedTakesThePlaceOfAllStepsAlsoDuringABlow()
    {
        Start(enemyAt: 1.5f, Blow, Finish, Sip);
        Give(new AbilityOrder(Find("blow"), new(_enemy)));
        Give(new AbilityOrder(Find("sip"), new(_user)) { IsAdded = true });
        RunUntil("started blow");
        Assert.IsNull(Give(new AbilityOrder(Find("finish"), new(_enemy))).Refusal);
        RunUntil("used finish");
        Run(10);

        Assert.DoesNotContain("used sip", _told);
    }

    [TestMethod]
    public void AnAddedWalkMayLeadToWhereSomebodyStandsNowOrNoWayLeads()
    {
        Start(enemyAt: 6, Sip);
        Give(new AbilityOrder(Find("sip"), new(_user)));
        GiveWalk(2);
        Assert.AreEqual(new DefinitionId("ore:no-place"), GiveWalk(500, isAdded: true).Refusal?.Kind);
        Assert.IsNull(GiveWalk(6, isAdded: true).Refusal);
        Assert.IsNotNull(GiveWalk(6).Refusal);
    }

    [TestMethod]
    public void OnlySoManyOrdersFollowEachOther()
    {
        _orderOptions = _orderOptions with { MostSteps = 2 };
        Start(enemyAt: 6, Sip);
        AbilityOrder sip = new(Find("sip"), new(_user)) { IsAdded = true };
        GiveWalk(3);
        Assert.IsNull(Give(sip).Refusal);
        Assert.AreEqual(new DefinitionId("ore:too-many-steps"), Give(sip).Refusal?.Kind);
    }

    [TestMethod]
    public void AThrowEndsNeitherAWalkNorTheStepAfterIt()
    {
        Start(enemyAt: 6, Finish, Sip);
        GiveWalk(2);
        Give(new AbilityOrder(Find("finish"), new(_enemy)) { IsAdded = true });
        Run(1);
        EntityId fling = _world.Attach(_user, new Fling(-MathF.PI / 2, 2, 1.5f));
        while (_world.Exists(fling))
        {
            Assert.DoesNotContain("started finish", _told);
            Run(1);
        }
        RunUntil("used finish");
    }

    private void PutBlowInFront(bool repeats) =>
        _world.Attach(new Attach(_user, Simulation.Abilities.Abilities.MakeOrder(Find("blow"), new(_enemy)) with { RepeatsInFront = repeats }) { Placing = Placing.InFront });

    private OrderReply Give(AbilityOrder order)
    {
        using PlayerOrders orders = new();
        orders.Begin(_world);
        return orders.Give(_abilities.UseOrder, _user, order);
    }

    private OrderReply GiveWalk(float x, bool isAdded = false)
    {
        using PlayerOrders orders = new();
        orders.Begin(_world);
        return orders.Give(_abilities.Options.Orders.Walk, _user, new WalkOrder(new NavigationPlace(new Vector3(x, 0, 0)), 5, Within: 0) { IsAdded = isAdded });
    }

    // Without a load, after which the list would begin anew.
    private void StepOnly(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }
}
