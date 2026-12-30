// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Combat;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests;

public sealed partial class AwarenessTests
{
    [TestMethod]
    public void AGroupHearsOfAPlaceWithoutWho()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5)] });
        EntityId listener = CreateAt(0, 0, new Member(group));
        _ = CreateAt(0, -5, new Member(group));
        _world.Step();
        _world.Attach(listener, new Rumor(default, new DefinitionId("noise")) { Place = At(0, 7) });
        Run(0.2f);
        AssertTold("0 noticed nobody by noise at 7", "1 noticed nobody by ai:friend at 7");
    }

    [TestMethod]
    public void AGroupIsAlarmedTogetherAndFeelsTheHarmOfEach()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5) { Range = 20 }] });
        EntityId watcher = CreateAt(0, 0, new Sight(10), new Member(group));
        EntityId friend = CreateAt(0, -15, new Sight(10), new Member(group));
        EntityId far = CreateAt(0, -40, new Sight(10), new Member(group));
        EntityId enemy = CreateAt(0, 5);
        Run(0.5f);
        AssertTold("0 noticed 3 by ai:sight at 5, seen", "1 noticed 3 by ai:friend at 5");
        _world.Request(_life.Strike, new Strike(watcher, enemy, new BlowNumbers([new HarmRange(default, 40, 40)])));
        _world.Step();
        Assert.AreEqual(40, Known(watcher, enemy).Threat, 1e-6);
        Assert.AreEqual(20, Known(friend, enemy).Threat, 1e-6);
        Assert.IsFalse(_awareness.TryGetKnown(_world.View, far, enemy, out _));
        AssertTold();
    }

    // Only one of the two friends is in range of both who are struck. All lands between two steps, and is saved before the group tells it.
    [TestMethod]
    [DataRow("nobody", 30, 20)]
    [DataRow("struck", 30, 20)]
    [DataRow("enemy", 0, 0)]
    [DataRow("group", 0, 0)]
    [DataRow("asleep", 0, 0)]
    public void AGroupTellsEachOnceAStepOfAllWhomOneSourceHasStruck(string gone, double near, double far)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5) { Range = 20 }] });
        EntityId[] struck = [CreateAt(0, 0, new Member(group)), CreateAt(0, -30, new Member(group))];
        EntityId nearBoth = CreateAt(0, -15, new Member(group));
        EntityId nearOne = CreateAt(0, 15, new Member(group));
        EntityId enemy = CreateAt(0, 5);
        _world.Step();
        _world.Request(_life.Harm, new Harm(struck[0], 40) { Source = enemy });
        _world.Request(_life.Harm, new Harm(struck[1], 20) { Source = enemy });
        _world.Land();
        Assert.IsFalse(Knows(nearBoth, enemy));
        if (gone == "asleep")
        {
            EntityId[] all = [.. struck, nearBoth, nearOne];
            Array.ForEach(all, one => _world.Leave(one));
            _world.Land();
            Assert.IsTrue(_world.View.IsAway(group));
            Array.ForEach(all, one => _world.Return(one));
            _world.Land();
        }
        else if (gone != "nobody")
        {
            _world.Remove(gone == "struck" ? struck[0] : gone == "enemy" ? enemy : group);
            _world.Land();
        }
        SaveAndLoad();
        List<EntityId> told = [];
        _world.Events.Listen<ThreatRose>(rose => told.Add(rose.Event.Observer));
        _world.Step();
        _world.Events.Deliver();

        double ThreatTo(EntityId friend) => _awareness.TryGetKnown(_world.View, friend, enemy, out KnownOther known) ? known.Threat : 0;
        Assert.AreEqual((near, far), (Math.Round(ThreatTo(nearBoth), 6), Math.Round(ThreatTo(nearOne), 6)));
        Assert.AreSequenceEqual(near > 0 ? [nearBoth, nearOne] : [], told);
        SaveAndLoad();
        _world.Step();
        Assert.IsLessThanOrEqualTo(near, ThreatTo(nearBoth), "Nothing is told twice.");
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(30)]
    [DataRow(80)]
    public void AGroupOfManyTellsAllInOneStep(int sources)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5)] });
        EntityId[] members = [.. Enumerable.Range(0, 100).Select(index => CreateAt(index % 10, -index / 10, new Member(group)))];
        EntityId[] enemies = [.. Enumerable.Range(0, sources).Select(index => CreateAt(index % 10, 5 + (index / 10)))];
        _world.Step();
        List<(EntityId, EntityId)> told = [];
        _world.Events.Listen<ThreatRose>(rose => told.Add((rose.Event.Observer, rose.Event.Other)));
        for (int source = 0; source < sources; source++)
        {
            _world.Request(_life.Harm, new Harm(members[source], 8) { Source = enemies[source] });
        }
        _world.Step();
        _world.Events.Deliver();
        Assert.HasCount((members.Length - 1) * sources, told.Distinct());
        _world.Step();
        _world.Events.Deliver();
        Assert.HasCount((members.Length - 1) * sources, told);
    }

    // The first who is told takes one with them who has been told already, and one who has not.
    [TestMethod]
    public void AGroupOfManyPassesOverNobodyWhenSomeAreGoneMeanwhile()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5)] });
        EntityId[] members = [.. Enumerable.Range(0, 100).Select(index => CreateAt(index % 10, -index / 10, new Member(group)))];
        EntityId enemy = CreateAt(0, 5);
        _world.Attach(members[10], new TakesAlong([members[1], members[90]]));
        _world.Step();
        List<EntityId> told = [];
        _world.Events.Listen<ThreatRose>(rose => told.Add(rose.Event.Observer));
        _world.Request(_life.Harm, new Harm(members[0], 8) { Source = enemy });
        _world.Step();
        _world.Events.Deliver();
        Assert.AreSequenceEqual(members.Where((_, index) => index is not (0 or 90)), told);
    }

    [TestMethod]
    [DataRow(true, 0.5)]
    [DataRow(false, 0.5)]
    [DataRow(true, 0.0)]
    public void AGroupTellsEachAbilityAndEachSourceByItself(bool knowsThem, double share)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(share)] });
        EntityId struck = CreateAt(0, 0, new Member(group));
        EntityId friend = CreateAt(0, -5, new Sight(knowsThem ? 20 : 1), new Member(group));
        EntityId[] enemies = [CreateAt(0, 5), CreateAt(0, 6)];
        Run(1);
        List<(EntityId, double)> told = [];
        _world.Events.Listen<ThreatRose>(rose =>
        {
            if (rose.Event.Observer == friend)
            {
                told.Add((rose.Event.Other, Math.Round(rose.Event.Threat, 6)));
            }
        });
        _world.Request(_life.Harm, new Harm(struck, 8) { Source = enemies[0], Ability = new DefinitionId("cut") });
        _world.Request(_life.Harm, new Harm(struck, 6) { Source = enemies[0], Ability = new DefinitionId("burn") });
        _world.Request(_life.Harm, new Harm(struck, 4) { Source = enemies[1] });
        _world.Request(_life.Harm, new Harm(struck, 2) { Source = enemies[0], Ability = new DefinitionId("cut") });
        _world.Step();
        _world.Events.Deliver();
        Assert.AreSequenceEqual(share > 0 ? [(enemies[0], 5), (enemies[0], 8), (enemies[1], 2)] : [], told);
        Assert.IsTrue(Knows(friend, enemies[0]) && Knows(friend, enemies[1]));
    }

    [TestMethod]
    [DataRow(17)]
    [DataRow(18)]
    [DataRow(60)]
    public void TheNearestOfAGroupAreToldAtOnceAndTheOthersLearnAtTheirNextLook(int members)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5)] });
        List<EntityId> friends = [];
        _ = CreateAt(0, 0, new Sight(10), new Member(group));
        for (int count = 1; count < members; count++)
        {
            friends.Add(CreateAt(0, -8 - count, new Sight(10), new Member(group)));
        }
        Run(1);
        EntityId enemy = CreateAt(0, 5);
        List<int> learned = [];
        while (learned.Sum() < friends.Count && _world.Tick < 100)
        {
            Run(1f / TicksPerSecond);
            int known = friends.Count(friend => Knows(friend, enemy));
            if (known > 0)
            {
                learned.Add(known - learned.Sum());
            }
        }

        Assert.AreEqual(friends.Count, learned.Sum());
        Assert.IsTrue(friends.Take(16).All(friend => Knows(friend, enemy)));
        Assert.IsGreaterThanOrEqualTo(16, learned[0]);
        Assert.IsLessThanOrEqualTo((TicksPerSecond / 2) + 1, learned.Count);
        // Their looks stay spread over the steps of a period.
        Assert.IsLessThanOrEqualTo(Math.Max(2, (members - 17) / 3), learned.Skip(1).DefaultIfEmpty().Max());

        // Nobody forgets whom one of them sees, and all do together once nobody does.
        Run(5);
        Assert.AreEqual(friends.Count, friends.Count(friend => Knows(friend, enemy)));
        _hidden.Add(enemy);
        Run(2.4f);
        Assert.AreEqual(friends.Count, friends.Count(friend => Knows(friend, enemy)));
        Run(1.2f);
        Assert.AreEqual(0, friends.Count(friend => Knows(friend, enemy)));
    }

    [TestMethod]
    public void EachPartOfAGroupKnowsWhomItsOwnSee()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5) { Range = 20 }] });
        _ = CreateAt(0, 0, new Sight(70), new Member(group));
        EntityId friend = CreateAt(0, -15, new Sight(10), new Member(group));
        _ = CreateAt(0, 100, new Sight(70), new Member(group));
        EntityId other = CreateAt(0, 115, new Sight(10), new Member(group));
        EntityId enemy = CreateAt(0, 50);
        Run(1);
        for (int second = 0; second < 6; second++)
        {
            Run(1);
            Assert.IsTrue(Knows(friend, enemy));
            Assert.IsTrue(Knows(other, enemy));
        }
    }

    // Each stands where another one stood in another row, so that they look in each order.
    [TestMethod]
    [DataRow(-5, 0, 18)]
    [DataRow(-5, 18, 0)]
    [DataRow(0, -5, 18)]
    [DataRow(0, 18, -5)]
    [DataRow(18, -5, 0)]
    [DataRow(18, 0, -5)]
    public void WhoeverIsNearOneOfThoseWhoSeeKnowsInWhateverOrderTheyLook(int first, int second, int third)
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5) { Range = 20 }] });
        int[] places = [first, second, third];
        EntityId[] members = [.. places.Select(z => CreateAt(0, z, new Sight(10), new Member(group)))];
        EntityId enemy = CreateAt(0, 4);
        Run(1.5f);
        for (int step = 0; step < 5 * TicksPerSecond; step++)
        {
            Run(1f / TicksPerSecond);
            Assert.IsTrue(Knows(members[Array.IndexOf(places, 18)], enemy));
        }
    }

    [TestMethod]
    public void SomebodySeenFromManyPlacesIsKnownNearEach()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5) { Range = 20 }] });
        List<EntityId> friends = [];
        for (int place = 0; place < 8; place++)
        {
            _ = CreateAt(place * 30, 0, new Sight(300), new Member(group));
            friends.Add(CreateAt(place * 30, -18, new Sight(10), new Member(group)));
        }
        EntityId enemy = CreateAt(100, 50);
        Run(1.5f);
        for (int step = 0; step < 5 * TicksPerSecond; step++)
        {
            Run(1f / TicksPerSecond);
            Assert.AreEqual(friends.Count, friends.Count(friend => Knows(friend, enemy)));
        }
    }

    [TestMethod]
    public void WhoeverDoesNotLookIsToldOnceSomebodyNearThemSees()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5) { Range = 20 }] });
        _ = CreateAt(0, 0, new Sight(10), new Member(group));
        _ = CreateAt(0, 17, new Sight(10), new Member(group));
        EntityId blind = CreateAt(0, 35, new Member(group));
        EntityId enemy = CreateAt(0, 5);
        Run(1);
        Assert.IsFalse(Knows(blind, enemy));
        Put(enemy, 0, 9);
        Run(0.6f);
        Assert.IsTrue(Knows(blind, enemy));
    }

    [TestMethod]
    public void AMemberWhoseMemoryFailsSeesAndTellsTheirGroup()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5)] });
        EntityId looks = CreateAt(0, 0, new Sight(10), new Member(group));
        _faulty.Add(looks);
        EntityId blind = CreateAt(0, -5, new Member(group));
        EntityId enemy = CreateAt(0, 5);
        _world.ThrowsOnRuleError = false;
        for (int step = 0; step < 2 * TicksPerSecond; step++)
        {
            _world.Step();
        }
        Assert.AreEqual((true, true), (Knows(looks, enemy), Knows(blind, enemy)));
    }

    [TestMethod]
    public void AMemberWithoutAPlaceIsToldAndKeepsItFromNobodyElse()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5)] });
        _ = CreateAt(0, 0, new Sight(10), new Member(group));
        EntityId blind = CreateAt(0, -5, new Member(group));
        EntityId commander = _world.Create(new NewEntity { States = [_life.WithFull()], Rules = [new Member(group)] });
        EntityId enemy = CreateAt(0, 5);
        Run(1);
        Assert.AreEqual((true, true), (Knows(blind, enemy), Knows(commander, enemy)));
    }

    [TestMethod]
    public void WhoeverHasForgottenIsToldAgainByAMemberWhoRemembersLonger()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5)] });
        _patient.Add(CreateAt(0, 0, new Sight(10), new Member(group)));
        EntityId blind = CreateAt(0, -5, new Member(group));
        EntityId enemy = CreateAt(0, 5);
        Run(1);
        Assert.IsTrue(Knows(blind, enemy));
        _hidden.Add(enemy);
        Run(10);
        Assert.IsFalse(Knows(blind, enemy));
        _hidden.Clear();
        Run(1);
        Assert.IsTrue(Knows(blind, enemy));
    }

    [TestMethod]
    public void AMemberWhoForgetsSoonDoesNotMakeTheGroupForget()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5)] });
        _patient.Add(CreateAt(0, 0, new Sight(10), new Member(group)));
        _ = CreateAt(0, -30, new Sight(10), new Member(group));
        EntityId enemy = CreateAt(0, 5);
        _ = CreateAt(0, -35);
        Run(1);
        _hidden.Add(enemy);
        Run(5);
        EntityId joiner = CreateAt(0, -60, new Sight(10), new Member(group));
        _patient.Add(joiner);
        Run(1);
        Assert.IsTrue(Knows(joiner, enemy));
    }

    [TestMethod]
    public void WhoeverJoinsAGroupLearnsAndWhoeverLeavesItHearsNothingMore()
    {
        EntityId group = _world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(0.5)] });
        _ = CreateAt(0, 0, new Sight(10), new Member(group));
        EntityId leaver = CreateAt(0, -15, new Sight(10), new Member(group));
        EntityId enemy = CreateAt(0, 5);
        Run(4);
        List<EntityId> rules = [];
        _world.View.FindRules(leaver, rules);
        _world.End(rules.Find(rule => _world.View.GetParameters(rule) is Member));
        EntityId joiner = CreateAt(0, -20, new Sight(10), new Member(group));
        Run(0.7f);
        Assert.IsTrue(Knows(leaver, enemy));
        Assert.AreEqual(NoticedBy.Friend, Known(joiner, enemy).How);
        Run(3);
        Assert.IsFalse(Knows(leaver, enemy));
        Assert.IsTrue(Knows(joiner, enemy));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AllWhoAreNoticedShareOneAlarmUnlessWhoeverNoticedThemFalls(bool falls)
    {
        EntityId observer = CreateAt(0, 0, new Sight(10));
        EntityId friend = CreateAt(0, -8);
        _alarmed.Add(friend);
        // The friend has a memory already.
        _world.Attach(friend, new Rumor(default, new DefinitionId("noise")) { Place = At(0, 7) });
        Run(1);
        EntityId one = CreateAt(0, 5);
        EntityId other = CreateAt(0, 6);
        while (!Knows(observer, other) && _world.Tick < 100)
        {
            Run(1f / TicksPerSecond);
        }
        Assert.IsTrue(Knows(observer, one));
        Assert.IsFalse(Knows(friend, one));
        if (falls)
        {
            _world.Request(_life.Harm, new Harm(observer, 200));
            _world.Land();
        }
        Run(1f / TicksPerSecond);
        Assert.AreEqual(!falls, Knows(friend, one));
        Assert.AreEqual(!falls, Knows(friend, other));
    }
}
