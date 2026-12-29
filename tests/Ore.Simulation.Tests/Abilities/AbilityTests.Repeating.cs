// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Abilities;

public sealed partial class AbilityTests
{
    [TestMethod]
    public void BlowGoesOnUntilTheTargetIsDeadAndThatIsNoFailure()
    {
        Start(enemyAt: 4, Blow);
        Use("blow");
        Run(150);
        Assert.IsTrue(_life.IsDead(View, _enemy));
        Assert.AreEqual(10, _told.Count(told => told == "used blow"));
        Assert.IsFalse(_told.Exists(told => told.StartsWith("refused", StringComparison.Ordinal)));
        Assert.IsFalse(Has(_user, typeof(UseAbility)));
    }

    [TestMethod]
    public void RepeatingWaitsForItsOwnCooldownAndEndsForAnyOtherReason()
    {
        Start(enemyAt: 5, Bolt.Replace("\"marks\"", "\"repeats\": true, \"marks\"", StringComparison.Ordinal));
        Use("bolt");
        Run(60);
        Assert.AreEqual(2, _told.Count(told => told == "used bolt"));
        Assert.AreEqual("refused bolt: abilities:too_expensive", _told[^1]);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RepeatingThatWaitsForItsPriceGoesOnWithTheSameTargetOnceItCanBePaid(bool isLostInTheWindUp)
    {
        Start(enemyAt: 5, Bolt.Replace("\"marks\"", "\"repeats\": true, \"marks\"", StringComparison.Ordinal));
        Give(new AbilityOrder(Find("bolt"), new(_enemy)) { WaitsForPrice = true });
        if (isLostInTheWindUp)
        {
            RunUntil("used bolt");
            _told.Clear();
            RunUntil("started bolt");
            _world.ChangeAmount(new(_user, _mana, -20));
        }
        Run(60);
        int before = isLostInTheWindUp ? 0 : 2;
        Assert.AreEqual(before, _told.Count(told => told == "used bolt"));
        EntityId stun = _world.Attach(_user, new Holds("stunned"));
        _world.PutBodies([new(_enemy, new NavigationPlace(new Vector3(15, 0, 0)))]);
        Run(15);
        _world.End(stun);
        Run(15);
        Assert.AreEqual(0, View.GetPlace(_user).Position.X, 0.01f);

        _world.ChangeAmount(new(_user, _mana, 50));
        Run(40);
        Assert.IsGreaterThan(before, _told.Count(told => told == "used bolt"));
        Assert.IsFalse(_told.Exists(told => told.StartsWith("refused", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void WhateverComesAfterARepeatingOrderDoesNotWaitForItsPrice()
    {
        Start(enemyAt: 5, """ "id": "pray", "targets": "self", "costs": { "mana": 50 }, "windUp": 0.3, "repeats": true, "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        Give(new AbilityOrder(Find("pray"), new(_user)) { WaitsForPrice = true });
        Run(20);
        Assert.IsTrue(Has(_user, typeof(UseAbility)));
        GiveWalk(-6, isAdded: true);
        Run(60);
        Assert.IsFalse(Has(_user, typeof(UseAbility)));
        Assert.AreEqual(-6, View.GetPlace(_user).Position.X, 0.3f);
    }

    [TestMethod]
    public void WhoeverTurnsToAnotherDuringTheCooldownStrikesNoSoonerAndNoLater()
    {
        List<long> StrikeThreeTimes(int turns)
        {
            _told.Clear();
            Start(enemyAt: 2, """ "id": "slam", "targets": "enemy", "range": { "most": 4 }, "windUp": 0.3, "recovery": 0.3, "repeats": true, "cooldown": { "seconds": 2 }, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 10 }] } }] """);
            EntityId[] enemies = [_enemy, Create(2, z: 1)];
            Use("slam");
            List<long> uses = [];
            for (int step = 0; step < 100 && uses.Count < 3; step++)
            {
                int before = _told.Count(told => told == "used slam");
                Run(1);
                if (_told.Count(told => told == "used slam") > before)
                {
                    uses.Add(_world.Tick);
                }
                // The use is over after 3 more steps, and the cooldown after 20. Each click is at who is not the target now.
                else if (uses.Count > 0 && _world.Tick - uses[^1] is > 4 and var since && since <= 4 + turns)
                {
                    Assert.IsNull(_abilities.Use(_world, _user, Find("slam"), new(enemies[(since + uses.Count + 1) % 2])));
                }
            }
            Assert.AreEqual(turns == 0 ? 70 : 80, EnemyLife);
            return uses;
        }

        List<long> uses = StrikeThreeTimes(turns: 0);

        Assert.HasCount(3, uses);
        Assert.AreSequenceEqual(uses, StrikeThreeTimes(turns: 13));
    }

    [TestMethod]
    public void WhoeverTurnsToAnotherDuringTheCooldownLeavesTheirTurnToTheNext()
    {
        _attackLimit = 1;
        Start(enemyAt: 1.5f, Blow.Replace("\"repeats\": true", "\"repeats\": true, \"cooldown\": { \"seconds\": 4 }", StringComparison.Ordinal));
        EntityId other = Create(-1.5f);
        EntityId next = Create(4);
        Use("blow");
        RunUntil("used blow");
        Assert.IsNull(_abilities.Use(_world, next, Find("blow"), new(_enemy)));
        Run(10);
        Assert.AreEqual(90, EnemyLife);

        PlayerOrders orders = new();
        orders.Begin(_world);
        Assert.IsNull(orders.Give(_abilities.UseOrder, _user, new AbilityOrder(Find("blow"), new(other))).Refusal);
        Run(20);

        Assert.AreEqual(80, EnemyLife);
        Assert.AreEqual(100, View.Get(other, _life));
    }

    [TestMethod]
    public void OrderToWalkEndsTheWindUpWithoutACostAndTheNextAbilityWaitsForTheRecovery()
    {
        Start(enemyAt: 5, Bolt, Blow.Replace("\"most\": 1", "\"most\": 9", StringComparison.Ordinal));
        Use("bolt");
        Run(3);
        Walk();
        Run(1);
        AssertTold("started bolt", "ended bolt: Cancelled");
        Assert.AreEqual(50, Mana);
        Assert.IsNull(Check("bolt", null));

        _world.PutBodies([new BodyPlacement(_user, default)]);
        Use("bolt");
        Run(7);
        Walk();
        Run(1);
        Use("blow");
        Run(1);
        AssertTold("started bolt", "used bolt", "harmed by bolt");
        Assert.AreEqual(-0.3f, View.GetPlace(_user).Position.Z, 0.35f);
        Run(20);
        Assert.AreSequenceEqual(["ended bolt: Finished", "started blow", "used blow"], _told.Take(3));
    }

    [TestMethod]
    public void ClickStrikesOnceAndAHeldButtonUntilItIsLetGoOrAWalkIsOrdered()
    {
        int CountUsed() => _told.Count(told => told == "used blow");
        Start(enemyAt: 1.5f, Blow.Replace("\"least\": 10", "\"least\": 5", StringComparison.Ordinal));
        Use("blow", isOnce: true);
        Run(30);
        Assert.AreEqual(1, CountUsed());
        Assert.IsFalse(Has(_user, typeof(UseAbility)));

        _told.Clear();
        Use("blow");
        Run(30);
        Assert.IsGreaterThan(2, CountUsed());
        _told.Clear();
        RunUntil("started blow");
        _told.Clear();
        _abilities.StopRepeating(_world, _user);
        Assert.IsTrue(Has(_user, typeof(UseAbility)), "Another click would cancel the blow.");
        Run(30);
        AssertTold("used blow", "harmed by blow", "ended blow: Finished");

        // Let go before the first blow, and while the next waits for one that is given once.
        Use("blow", isOnce: true);
        Run(1);
        Assert.IsNull(_abilities.Use(_world, _user, Find("blow"), new(_enemy)));
        _abilities.StopRepeating(_world, _user);
        Run(40);
        Assert.AreEqual(2, CountUsed());
        Assert.IsFalse(Has(_user, typeof(UseAbility)));
        _told.Clear();

        Use("blow");
        RunUntil("used blow");
        Walk();
        Run(30);
        Assert.AreEqual(1, CountUsed());
        Assert.IsLessThan(-1, View.GetPlace(_user).Position.Z);
    }

    [TestMethod]
    public void RepeatingThatIsStoppedInTheCooldownIsOverAtOnceAndNobodyIsRefused()
    {
        Start(enemyAt: 5, Bolt.Replace("\"marks\"", "\"repeats\": true, \"marks\"", StringComparison.Ordinal));
        Use("bolt");
        RunUntil("ended bolt: Finished");
        Run(1);
        Assert.IsTrue(Has(_user, typeof(UseAbility)));
        _told.Clear();
        _abilities.StopRepeating(_world, _user);
        Run(1);
        Assert.IsFalse(Has(_user, typeof(UseAbility)));
        Run(30);
        AssertTold();
    }

    [TestMethod]
    public void OnlyTheNewestWaitsAsTheNextAndQueuedOrdersOfTheGameAreLeftAlone()
    {
        Start(enemyAt: 1.5f, Blow, Bolt.Replace("\"least\": 2, \"most\"", "\"most\"", StringComparison.Ordinal), """ "id": "shout", "targets": "self", "do": [{ "attach": { "rule": "note" }, "to": "user" }] """);
        Use("blow");
        Run(8);
        _world.Attach(new Attach(_user, Simulation.Abilities.Abilities.MakeOrder(Find("shout"), new(_user))) { Placing = Placing.AtEnd });
        Use("bolt");
        foreach (string name in (string[])["blow", "bolt"])
        {
            Assert.IsNull(_abilities.Use(_world, _user, Find(name), new(_enemy)));
        }
        _world.Land();
        List<EntityId> line = [];
        View.FindStack(_user, Line, line);
        Assert.HasCount(3, line);
        Run(30);
        Assert.AreEqual(1, _told.Count(told => told == "used bolt"));
        Assert.AreEqual(1, _told.Count(told => told == "used shout"));
        Assert.IsFalse(Has(_user, typeof(UseAbility)));
    }
}
