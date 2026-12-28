// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions;
using Ore.AI.Fleeing;
using Ore.Content;
using Ore.Navigation.DotRecast;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.AI.Tests.Decisions;

public sealed partial class BrainTests
{
    [TestMethod]
    public void ADecisionThatFailsIsTriedAgainAfterThePeriod()
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat()]));
        CreateEnemy(0, 4);
        Run(1, actor);
        AssertOrders("Fight 1");
        _world.ThrowsOnRuleError = false;
        _failing = actor;
        int failed = 0;
        for (int step = 0; step < 2 * TicksPerSecond; step++)
        {
            _world.Step();
            failed += _world.Errors.Count;
        }
        Assert.AreEqual(4, failed);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void EachActorIgnoresAsLongAsTheGameSays(bool isForgiving)
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat()]));
        _forgiving = isForgiving ? actor : default;
        _ = CreateEnemy(0, 3);
        Run(1, actor);
        List<EntityId> rules = [];
        _world.View.FindStack(actor, Line, rules);
        _world.End(rules[0], EndReason.Failed, new Refusal("no way"));
        Run(1.5f, actor);
        AssertOrders(isForgiving ? ["Fight 1", "none", "Fight 1"] : ["Fight 1", "none"]);
    }

    [TestMethod]
    public void WhoeverCouldNotBeAttackedIsTriedAgainSoonerIfThereIsNobodyElse()
    {
        Build(delay: null, retrySeconds: 0.5f);
        _standsStill = true;
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat()]));
        _ = CreateEnemy(0, 3);
        EntityId far = CreateEnemy(0, 6);
        Run(1, actor);
        AssertOrders("Fight 1");
        EndOrder(actor, EndReason.Failed);
        Run(1.5f, actor);
        AssertOrders("Fight 2");
        _world.Request(_life.Kill, new Kill(far));
        Run(0.5f, actor);
        AssertOrders("Fight 1");
        EndOrder(actor, EndReason.Failed);
        Run(1.2f, actor);
        AssertOrders("none", "Fight 1");

        // An order that did not fail makes them count like any other.
        _ = CreateEnemy(0, 6);
        EndOrder(actor, EndReason.Finished);
        Run(1, actor);
        Assert.AreEqual("Fight 1", _orders.LastOrDefault("Fight 1"));
    }

    [TestMethod]
    public void WhoeverIsLetGoAfterASecondTryIsIgnoredForTheWholeTime()
    {
        Build(delay: null, retrySeconds: 0.5f);
        _standsStill = true;
        EntityId leader = CreateAt(0, 0);
        EntityId actor = CreateAt(0, 1, new Sight(30), new Brain([new AttackThreat()]), new Guard(leader));
        _ = CreateEnemy(0, 4);
        Run(1, actor);
        EndOrder(actor, EndReason.Failed);
        Run(1.2f, actor);
        AssertOrders("Fight 2", "none", "Fight 2");
        _world.PutBodies([new(actor, At(0, -Leash - 1))]);
        Run(0.6f, actor);
        _world.PutBodies([new(actor, At(0, 1))]);
        Run(1.5f, actor);
        AssertOrders("none");
        Run(2, actor);
        AssertOrders("Fight 2");
    }

    private void EndOrder(EntityId actor, EndReason reason)
    {
        List<EntityId> orders = [];
        _world.View.FindStack(actor, Line, orders);
        _world.End(orders[0], reason, reason == EndReason.Failed ? new Refusal("no way") : null);
    }

    [TestMethod]
    public void WhoeverCannotBeAttackedIsLeftOutAndAFailureIsNotRepeatedAtOnce()
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat()]));
        EntityId near = CreateEnemy(0, 3);
        _ = CreateEnemy(0, 6);
        _unreachable.Add(near);
        Run(1, actor);
        AssertOrders("Fight 2");
        _unreachable.Clear();
        List<EntityId> rules = [];
        _world.View.FindStack(actor, Line, rules);
        _world.End(rules[0], EndReason.Failed, new Refusal("no way"));
        Run(0.2f, actor);
        Assert.AreEqual("Fight 1", _orders[^1]);
    }

    [TestMethod]
    public void OrdersThatFailAreNotGivenAgainInTurns()
    {
        _failsToDance = true;
        EntityId actor = CreateAt(0, 0, new Brain([new DanceWhenAlone(5), new DanceWhenAlone(6), new DanceWhenAlone(7)]));
        Run(2, actor);
        Assert.AreEqual(3, _dances);
        Run(3, actor);
        Assert.AreEqual(6, _dances);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoeverGotAwayStaysAwayUnlessTheyAreToComeBack(bool comesBack)
    {
        Flee flee = new(new FleeSettings { Distance = 6, LeastDistance = 1, SafeDistance = 5 }, 5, 5) { BelowLife = 0.5, ComesBack = comesBack };
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([flee, new AttackThreat()]));
        _ = CreateEnemy(0, 3);
        _world.Request(_life.Harm, new Harm(actor, 60));
        for (int step = 0; step < 10 * TicksPerSecond && !_orders.Contains("Fight 1"); step++)
        {
            Run(1f / TicksPerSecond, actor);
        }
        Assert.AreEqual("MoveTo", _orders[0]);
        Assert.AreEqual(comesBack, _orders.Contains("Fight 1"));
    }

    [TestMethod]
    public void AnOrderWhoseReplacementIsRefusedIsStillTheirOwn()
    {
        EntityId actor = CreateAt(0, 0, new Sight(30), new Brain([new AttackThreat()]));
        _ = CreateEnemy(0, 6);
        Run(1.1f, actor);
        AssertOrders("Fight 1");
        EntityId strong = CreateEnemy(6, 0);
        _refused.Add(strong);
        _world.Request(_life.Harm, new Harm(actor, 50) { Source = strong });
        Run(1, actor);
        AssertOrders();
        Assert.IsTrue(_brains.Explain(_world.View, actor)!.IsOwn);
    }
}
