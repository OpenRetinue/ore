// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Simulation.Combat;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue.Tests;

/// <content>Whoever talks walks up, turns and gathers first.</content>
public sealed partial class ConversationTests
{
    [TestMethod]
    [TestCategory("Slow")]
    public void SpeakerWalksUpAndBothTurnBeforeTheTalkBegins()
    {
        EntityId speaker = CreateAt(0, 0);
        EntityId listener = CreateAt(0, 8);
        _world.Attach(listener, new MoveTo(new Walk(At(6, 8), 1)));
        Order(speaker, new Conversation(listener) { WalkSpeed = 4 });
        Run(1);
        // A stun on the way only delays it.
        _world.Attach(speaker, new Stun(0.5f));
        Run(1);
        Assert.IsEmpty(_shown);
        Run(4);
        AssertTold();
        Assert.AreSequenceEqual(["hello"], _shown);
        Assert.IsTrue(_conversations.TryFind(_world.View, listener, out EntityId talk));
        Vector3 between = _world.View.GetPlace(listener).Position - _world.View.GetPlace(speaker).Position;
        Assert.AreEqual(2, between.Length(), 0.5f);
        Assert.IsTrue(_world.View.IsFacing(speaker, _world.View.GetPlace(listener).Position, 0.1f));
        Assert.IsTrue(_world.View.IsFacing(listener, _world.View.GetPlace(speaker).Position, 0.1f));
        float x = _world.View.GetPlace(listener).Position.X;
        Run(1);
        Assert.AreEqual(x, _world.View.GetPlace(listener).Position.X, 1e-3f);

        GoOn(talk);
        GoOn(talk);
        AssertTold("Finished");
        Run(8);
        Assert.AreEqual(6, _world.View.GetPlace(listener).Position.X, 0.1f);
    }

    [TestMethod]
    public void ThePartyComesAlongAndTheTextIsChosenWhenAllAreThere()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new Formation([new(-1, 1.5f), new(1, 1.5f)])] });
        EntityId speaker = CreateAt(0, -8, new Member(group));
        EntityId[] friends = [CreateAt(-3, -11, new Member(group)), CreateAt(6, -18, new Member(group))];
        EntityId listener = CreateAt(0, 0, new Work());
        _script.Settings["start"] = new ConversationSettings { GathersParty = true };
        _script.Nodes["all"] = static teller => teller.Say("hello to all");
        _findNode = world => friends.All(friend => world.GetPlace(friend).Position.Z > -5) ? "all" : "start";
        Order(speaker, new Conversation(listener) { WalkSpeed = 4 });

        Run(1);
        Assert.IsTrue(Works(listener));
        Run(1.5f);
        Assert.IsFalse(Works(listener));
        Assert.IsEmpty(_shown);
        Run(4);

        AssertTold();
        Assert.AreSequenceEqual(["hello to all"], _shown);
        Assert.IsFalse(friends.Any(Gathers));
        foreach (float x in (float[])[-1, 1])
        {
            Assert.IsTrue(friends.Any(friend => Vector3.Distance(_world.View.GetPlace(friend).Position, new(x, 0, -3.5f)) < 0.6f), $"{x}");
        }
    }

    [TestMethod]
    public void ThePartyFollowsAListenerWhoWalksOffAndNobodyWaitsForWhoHasNoWay()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true });
        EntityId speaker = CreateAt(0, -8, new Member(group));
        EntityId friend = CreateAt(-3, -8, new Member(group));
        CreateAt(30, 0, new Member(group));
        EntityId listener = CreateAt(0, 0);
        _world.Attach(listener, new MoveTo(new Walk(At(0, 15), 2)));
        _script.Settings["start"] = new ConversationSettings { GathersParty = true };
        Order(speaker, new Conversation(listener) { WalkSpeed = 4 });

        Run(9);

        AssertTold();
        Assert.AreSequenceEqual(["hello"], _shown);
        Assert.IsGreaterThan(3, _world.View.GetPlace(speaker).Position.Z);
        Assert.IsLessThan(2, Vector3.Distance(_world.View.GetPlace(speaker).Position, _world.View.GetPlace(friend).Position));
    }

    [TestMethod]
    [DataRow("strike", "Failed: somebody was attacked")]
    [DataRow("walk away", "Replaced")]
    public void WhatEndsTheTalkOnTheWayFreesTheParty(string how, string told)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true });
        EntityId speaker = CreateAt(0, -8, new Member(group));
        EntityId friend = CreateAt(-3, -8, new Member(group));
        _script.Settings["start"] = new ConversationSettings { GathersParty = true };
        Order(speaker, new Conversation(CreateAt(0, 0)) { WalkSpeed = 4 });
        Run(0.5f);
        Assert.IsTrue(Gathers(friend));

        if (how == "strike")
        {
            _world.Request(_life.Strike, new Strike(friend, CreateAt(-3, -10), new BlowNumbers([], HitChance: 0)));
        }
        else
        {
            _world.Attach(speaker, new Work());
        }
        Run(0.1f);

        AssertTold(told);
        Assert.IsFalse(Gathers(friend));
    }

    [TestMethod]
    public void SomebodyOnAPlinthIsReachedFromTheGroundAndNobodyWaitsForWhoIsOutOfReach()
    {
        EntityId speaker = CreateAt(-8, -2);
        EntityId statue = CreateAt(-8, -8, 1.2f);
        Order(speaker, new Conversation(statue) { WalkSpeed = 4 });
        Run(4);
        AssertTold();
        Assert.AreSequenceEqual(["hello"], _shown);

        EntityId island = CreateAt(30, 0);
        Order(speaker, new Conversation(island) { WalkSpeed = 4 });
        // They go as near as they can before they give up.
        Run(8);
        AssertTold("Replaced", "Failed: no way leads there");
        Assert.IsGreaterThan(18, _world.View.GetPlace(speaker).Position.X);
    }

    [TestMethod]
    public void NobodyTalksThroughAWall()
    {
        EntityId speaker = CreateAt(0, 10);
        EntityId listener = CreateAt(5, 10);
        _wall.Box = (3.4f, 5, 3.5f, 15);
        Order(speaker, new Conversation(listener) { WalkSpeed = 4 });
        Run(4);
        Assert.AreSequenceEqual(["hello"], _shown);
        Assert.IsTrue(_world.View.IsClear(speaker, listener));

        EntityId other = CreateAt(-8, -2);
        _wall.Box = (-10, -7.3f, -6, -7.2f);
        Order(other, new Conversation(CreateAt(-8, -8, 1.2f)) { WalkSpeed = 4 });
        Run(4);
        AssertTold("Failed: no way leads to where they can be seen");
    }

    [TestMethod]
    [DataRow(0, DisplayName = "on the ground")]
    [DataRow(1.2f, DisplayName = "on a plinth")]
    public void TwoWhoStandInSmokeTalk(float height)
    {
        _wall.Box = (-20, -20, 20, 20);
        _wall.Stops = SolidFor.Sight;
        Order(CreateAt(-8, -2), new Conversation(CreateAt(-8, -8, height)) { WalkSpeed = 4 });
        Run(4);
        AssertTold();
        Assert.AreSequenceEqual(["hello"], _shown);
    }

    [TestMethod]
    public void SpeakerWhoIsAddressedOnTheWayGoesOnAfterwards()
    {
        EntityId speaker = CreateAt(0, 0);
        EntityId listener = CreateAt(0, 10);
        EntityId talk = Order(speaker, new Conversation(listener) { WalkSpeed = 4 });
        Run(0.5f);
        EntityId other = Begin(CreateAt(2, 0), speaker);
        Assert.IsFalse(_world.View.IsAwake(talk));
        GoOn(other);
        GoOn(other);
        AssertTold("Finished");
        Run(5);
        AssertTold();
        Assert.IsTrue(_conversations.TryGetView(_world.View, talk, out _));
    }

    [TestMethod]
    public void AnOrderOfAPlayerWalksUpAndASecondClickDoesNotBeginTheTalkAnew()
    {
        EntityId speaker = CreateAt(0, 0);
        EntityId listener = CreateAt(0, 8);
        using PlayerOrders orders = new();
        orders.Begin(_world);
        OrderReply Click() => orders.Give(_conversations.TalkOrder, speaker, new TalkOrder(listener, 4));
        void Wait(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                _world.Step();
                _world.Events.Deliver();
            }
        }

        long number = Click().Number;
        Wait(10);
        Assert.AreEqual(number, Click().Number);
        Wait(80);
        Assert.IsTrue(_conversations.TryFind(_world.View, speaker, out EntityId talk));
        orders.Give(_conversations.GoOnOrder, speaker, View(talk).GoOn());
        Assert.IsNull(Click().Refusal);
        Assert.IsTrue(_conversations.TryFind(_world.View, speaker, out EntityId now));
        Assert.AreEqual(talk, now);
        Assert.AreEqual("bye", ((LinePause)View(talk).Waits).Line.Text);
        orders.Give(_conversations.GoOnOrder, speaker, View(talk).GoOn());
        Wait(1);

        Assert.IsTrue(orders.TryFind(number + 2, out OrderEntry entry));
        Assert.AreEqual((listener, EndReason.Finished), (entry.Note.Target, entry.End));
        _fighting.Add(listener);
        Assert.AreEqual("they fight", Click().Refusal?.Reason);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFunctionOfTheGameThatThrowsWhenTheyMeetEndsTheTalk(bool gathers)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true });
        EntityId speaker = CreateAt(0, -8, new Member(group));
        CreateAt(-3, -8, new Member(group));
        EntityId listener = CreateAt(0, 0, new Work());
        _script.Settings["start"] = new ConversationSettings { GathersParty = gathers };
        _world.ThrowsOnRuleError = false;
        Order(speaker, new Conversation(listener) { WalkSpeed = 4 });
        Run(0.5f);
        _findNode = world => !gathers || !Works(listener) ? throw new NotSupportedException("a fault of the game") : "start";
        for (int step = 0; step < 8 * TicksPerSecond && _told.Count == 0; step++)
        {
            Run(1f / TicksPerSecond);
        }
        Run(1);
        AssertTold("Failed: a fault of the game");
        Assert.IsTrue(Works(listener));
        Assert.ContainsSingle(_errors);
    }

    [TestMethod]
    public void ATalkWhoseWalkSomethingElseEndsIsBrokenOff()
    {
        Order(CreateAt(0, 0), new Conversation(CreateAt(0, 10)) { WalkSpeed = 4 });
        Run(0.5f);
        List<EntityId> found = [];
        _world.View.FindRules<Approach>(found);
        _world.End(Assert.ContainsSingle(found));
        Run(0.2f);
        AssertTold("Failed: it was broken off");
    }
}
