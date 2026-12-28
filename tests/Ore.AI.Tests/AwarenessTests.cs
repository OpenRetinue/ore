// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Groups;
using Ore.Simulation.Profiling;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Triggers;

namespace Ore.AI.Tests;

[TestClass]
public sealed partial class AwarenessTests
{
    private const int TicksPerSecond = 20;

    private readonly List<string> _told = [];
    private readonly List<EntityId> _bodies = [];
    private readonly HashSet<EntityId> _hidden = [];
    private readonly HashSet<EntityId> _faulty = [];
    private readonly HashSet<EntityId> _alarmed = [];
    private readonly HashSet<EntityId> _patient = [];
    private float _patience = 60;
    private readonly Wall _wall = new();
    private readonly SolidObstacles _level;
    private readonly Life _life;
    private readonly Awareness _awareness;
    private readonly RuleSchema _schema;
    private World _world;

    public AwarenessTests()
    {
        _level = new SolidObstacles(_wall);
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Full());
        rules.AddGroups(new GroupOptions());
        rules.AddProjectiles(new ProjectileOptions());
        _awareness = rules.AddAwareness(new AwarenessOptions
        {
            NearMissMeters = 2,
            Life = _life,
            CanNotice = (world, observer, other) =>
                _faulty.Contains(other) ? throw new NotSupportedException() : !_hidden.Contains(other) && !(world.TryGetGroup(observer, out EntityId one) && world.TryGetGroup(other, out EntityId two) && one == two),
            GetMemorySeconds = (_, observer, how) => _faulty.Contains(observer) ? how == NoticedBy.Friend ? throw new NotSupportedException() : float.NaN : how == new DefinitionId("noise") ? 1 : _patient.Contains(observer) ? _patience : 3,
            ThreatHalvesIn = 2,
            MostKnown = 3,
            // The first one created hates healers.
            GetThreat = (_, happened) => _faulty.Contains(happened.Source) ? throw new NotSupportedException() : happened.Amount * (happened.Kind == NoticedBy.Healing && happened.Observer == _bodies[0] ? 5 : 1),
            Alarms = (_, _, friend) => _faulty.Contains(friend) ? throw new NotSupportedException() : _alarmed.Contains(friend),
        });
        rules.AddSignalOnSight(rules.AddSignals());
        rules.AddRule("ear", 1, new EarRule(_told, _bodies));
        rules.AddRule("nose", 1, new NoseRule(_told, _bodies));
        rules.AddRule("wary", 1, new WaryRule(_awareness), WaryForms.Default.Single);
        rules.AddRule("rumor", 1, new RumorRule(_awareness));
        rules.AddRule("killer", 1, new KillerRule(_life));
        rules.AddRule("takes-along", 1, new TakesAlongRule());
        rules.AddRule("remover", 1, new RemoverRule());
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, TicksPerSecond, seed: 1, physics: new(_level)) { ThrowsOnRuleError = true };
    }

    [TestMethod]
    public void WhoeverIsSeenIsRememberedForAWhileWhereTheyWereLast()
    {
        // Looks towards +Z.
        EntityId observer = CreateAt(0, 0, new Sight(10, MathF.PI));
        EntityId other = CreateAt(0, -5);
        EntityId hidden = CreateAt(1, 5);
        _hidden.Add(hidden);
        Run(1);
        AssertTold();

        Put(other, 0, 5);
        Run(0.5f);
        AssertTold("0 noticed 1 by ai:sight at 5, seen");
        // Behind the back, and a little farther than the range.
        Put(other, 0, -11);
        Run(2);
        AssertTold();
        Assert.AreEqual(-11, Known(observer, other).Place.Position.Z);

        _wall.Z = -2;
        Put(other, 0, -8);
        Run(0.5f);
        AssertTold("0 lost sight of 1 at -11");
        Assert.IsFalse(Known(observer, other).IsSeen);
        Run(2);
        _wall.Z = null;
        Run(0.5f);
        AssertTold("0 noticed 1 by ai:sight at -8, seen");

        Put(other, 0, -20);
        // The look is up to half a second later, and the memory lasts for 3.
        Run(3);
        AssertTold("0 lost sight of 1 at -8");
        Run(0.55f);
        AssertTold("0 forgot 1 at -8");
        Assert.IsFalse(_awareness.TryGetKnown(_world.View, observer, other, out _));
    }

    [TestMethod]
    public void WhoeverCannotBeAskedAboutIsNotSeenAndHidesNobodyElse()
    {
        EntityId observer = CreateAt(0, 0, new Sight(10));
        EntityId known = CreateAt(0, 5);
        EntityId leaves = CreateAt(1, 5);
        Run(1);
        _faulty.UnionWith([known, CreateAt(2, 5)]);
        EntityId comes = CreateAt(3, 5);
        Put(leaves, 0, 20);
        _world.ThrowsOnRuleError = false;
        for (int step = 0; step < TicksPerSecond; step++)
        {
            _world.Step();
        }
        Assert.AreEqual((false, false, true), (Known(observer, known).IsSeen, Known(observer, leaves).IsSeen, Known(observer, comes).IsSeen));
    }

    [TestMethod]
    public void WhoeverStrikesIsNoticedAlsoIfTheirThreatAndTheMemoryOfThemFail()
    {
        EntityId observer = CreateAt(0, 0, new Sight(10));
        EntityId archer = CreateAt(0, 30);
        Run(1);
        _faulty.UnionWith([observer, archer]);
        _world.ThrowsOnRuleError = false;
        _world.Request(_life.Harm, new Harm(observer, 10) { Source = archer });
        _world.Step();
        Assert.IsNotEmpty(_world.Errors);
        for (int step = 0; step < 2 * TicksPerSecond; step++)
        {
            _world.Step();
        }
        Assert.AreEqual(0, Known(observer, archer).Threat);
        for (int step = 0; step < 2 * TicksPerSecond; step++)
        {
            _world.Step();
        }
        Assert.IsFalse(Knows(observer, archer));
    }

    [TestMethod]
    public void AFriendWhoCannotBeAskedAboutKeepsTheAlarmFromNobodyElse()
    {
        CreateAt(0, 0, new Sight(10));
        _faulty.Add(CreateAt(0, -3));
        EntityId friend = CreateAt(0, -8);
        _alarmed.Add(friend);
        EntityId other = CreateAt(0, 5);
        _world.ThrowsOnRuleError = false;
        for (int step = 0; step < 2 * TicksPerSecond; step++)
        {
            _world.Step();
        }
        Assert.IsTrue(Knows(friend, other));
    }

    // The observer looks again in the very step in which the memory is due.
    [TestMethod]
    public void WhoeverIsOutOfSightIsForgottenWhenItIsDueAndNotAfterTheNextLook()
    {
        EntityId observer = CreateAt(0, 0, new Sight(10));
        EntityId other = CreateAt(0, 5);
        Run(0.5f);
        _wall.Z = 2;
        while (Known(observer, other).IsSeen && _world.Tick < 100)
        {
            _world.Step();
        }
        long lost = _world.Tick;
        while (_awareness.TryGetKnown(_world.View, observer, other, out _) && _world.Tick < 200)
        {
            _world.Step();
        }

        Assert.AreEqual(3 * TicksPerSecond, _world.Tick - lost);
    }

    [TestMethod]
    public void OnlyTheNearestAreNoticedAndWhoeverIsDownSeesNobody()
    {
        EntityId observer = CreateAt(0, 0, new Sight(10) { Most = 2 });
        _ = CreateAt(0, 6);
        _ = CreateAt(0, 3);
        _ = CreateAt(0, 4);
        Run(1);
        AssertTold("0 noticed 2 by ai:sight at 3, seen", "0 noticed 3 by ai:sight at 4, seen");

        // The eyes go, and what they saw is forgotten like anything out of sight.
        List<EntityId> rules = [];
        _world.View.FindRules(observer, rules);
        _world.End(rules.Find(rule => _world.View.GetParameters(rule) is Sight));
        Run(0.1f);
        AssertTold("0 lost sight of 2 at 3", "0 lost sight of 3 at 4");
        Run(3);
        AssertTold("0 forgot 2 at 3", "0 forgot 3 at 4");
    }

    [TestMethod]
    public void OfThoseAsNearTheFirstCreatedAreNoticed()
    {
        EntityId[] others = [.. new[] { (5f, 0f), (-5, 0), (0, 5), (0, -5), (3, 4), (-3, 4), (3, -4), (-3, -4) }.Select(at => CreateAt(at.Item1, at.Item2))];
        _world.Step();
        // Whoever comes back is found after the others.
        foreach (EntityId other in others.Reverse())
        {
            _world.Leave(other);
            _world.Step();
            _world.Return(other);
            _world.Step();
        }
        _ = CreateAt(0, 0, new Sight(10) { Most = 3 });
        // Not saved and loaded in between, which would list everybody anew.
        for (int step = 0; step < TicksPerSecond; step++)
        {
            _world.Step();
        }
        AssertTold("8 noticed 0 by ai:sight at 0, seen", "8 noticed 1 by ai:sight at 0, seen", "8 noticed 2 by ai:sight at 5, seen");
    }

    [TestMethod]
    // Ends beside them, far behind them, and at a wall close behind them in the step in which it passes and in the next.
    [DataRow(1f, null, null, true)]
    [DataRow(1f, 0.5f, null, false)]
    [DataRow(2f, null, null, true)]
    [DataRow(2f, 0.5f, null, false)]
    [DataRow(2f, null, 0.9f, true)]
    [DataRow(2f, null, 1.6f, true)]
    public void AShotThatNarrowlyMissesGivesTheShooterAway(float seconds, float? nearMiss, float? wall, bool isNoticed)
    {
        _wall.Z = wall;
        EntityId observer = CreateAt(0, 0, new Sight(10, 1) { NearMiss = nearMiss });
        EntityId archer = CreateAt(0, -30);
        _world.Step();
        List<StruckUnseen> struck = [];
        _world.Events.Listen<StruckUnseen>(told => struck.Add(told.Event));
        _world.Create(new NewEntity
        {
            Projectile = new Projectile(new(1.5f, 1, -30), new(0, 0, 30), seconds) { Shooter = archer, Target = observer },
        });
        // Not saved and loaded in between, which would lose whoever listens.
        for (int step = 0; step < 2 * TicksPerSecond; step++)
        {
            _world.Step();
        }
        _world.Events.Deliver();
        AssertTold(isNoticed ? ["0 noticed 1 by ai:shot at -30"] : []);
        Assert.AreSequenceEqual(isNoticed ? [new StruckUnseen(observer, archer, At(0, -30))] : [], struck);
    }

    [TestMethod]
    public void WhoeverStrikesFromBehindIsKnownAndTheirThreatHalves()
    {
        EntityId observer = CreateAt(0, 0, new Sight(10, 1));
        EntityId archer = CreateAt(0, -30);
        _world.Step();
        _world.Request(_life.Strike, new Strike(observer, archer, new BlowNumbers([new HarmRange(default, 40, 40)])));
        _world.Step();
        AssertTold("0 noticed 1 by ai:harm at -30");
        Run(2);
        Assert.AreEqual(20, Known(observer, archer).Threat, 0.5);
        _world.Request(_life.Harm, new Harm(observer, 10) { Source = archer });
        Run(0.05f);
        Assert.AreEqual(30, Known(observer, archer).Threat, 0.7);
        Run(1);
        _world.Request(_life.Strike, new Strike(observer, archer, new BlowNumbers([new HarmRange(default, 10, 10)], HitChance: 0)));
        Run(0.05f);
        Assert.AreEqual(20.8, Known(observer, archer).Threat, 0.5);
        // The blow that missed has begun the time anew.
        Run(2.5f);
        AssertTold();
        Run(0.6f);
        AssertTold("0 forgot 1 at -30");
    }

    [TestMethod]
    public void SomebodyCanBeToldOfAPlaceWithoutWhoAndWithoutEyes()
    {
        EntityId observer = CreateAt(0, 0);
        _world.Attach(observer, new Rumor(default, new DefinitionId("noise")) { Place = At(0, 7) });
        Run(0.9f);
        AssertTold("0 noticed nobody by noise at 7");
        Run(0.2f);
        AssertTold("0 forgot nobody at 7");
    }

    [TestMethod]
    [DataRow(float.PositiveInfinity)]
    [DataRow(float.MaxValue)]
    [DataRow(1e17f)]
    public void SomebodyMayBeRememberedForEver(float seconds)
    {
        _patience = seconds;
        EntityId observer = CreateAt(0, 0, new Sight(10));
        _patient.Add(observer);
        EntityId enemy = CreateAt(0, 5);
        Run(1);
        // What is forgotten meanwhile takes nobody else with it.
        _world.Attach(observer, new Rumor(default, new DefinitionId("noise")) { Place = At(0, 7) });
        Run(0.5f);
        _hidden.Add(enemy);
        Run(10);
        Assert.IsTrue(Knows(observer, enemy));
    }

    [TestMethod]
    public void ThoseWhoComeIntoSightAtOneLookAreAlarmedAboutAndSoIsWhoeverFollows()
    {
        EntityId observer = CreateAt(0, 0, new Sight(10));
        EntityId friend = CreateAt(0, -8);
        _alarmed.Add(friend);
        EntityId one = CreateAt(0, 5);
        EntityId other = CreateAt(0, 6);
        _hidden.UnionWith([friend, one, other]);
        Run(1);
        _world.Attach(observer, new Rumor(one, NoticedBy.Friend));
        _world.Attach(observer, new Rumor(other, NoticedBy.Friend));
        Run(0.1f);
        Assert.IsTrue(Knows(observer, one) && Knows(observer, other));
        Assert.IsFalse(Knows(friend, one) || Knows(friend, other));

        _hidden.ExceptWith([one, other]);
        Run(1);
        Assert.IsTrue(Knows(friend, one));
        Assert.IsTrue(Knows(friend, other));

        EntityId late = CreateAt(0, 7);
        Run(1);
        Assert.IsTrue(Knows(friend, late));
    }

    [TestMethod]
    public void ACameraGivesASignalOnceItSeesSomebody()
    {
        EntityId camera = CreateAt(0, 0, new Sight(10), new SignalOnSight());
        _world.Attach(camera, new Rumor(CreateAt(0, 30), new DefinitionId("noise")));
        EntityId thief = CreateAt(0, 5);
        List<Signal> signals = [];
        using IDisposable listens = _world.Events.Listen<Signal>(told => signals.Add(told.Event));
        for (int step = 0; step < 2 * TicksPerSecond; step++)
        {
            _world.Step();
        }
        _world.Events.Deliver();

        Assert.AreEqual(new Signal(camera, thief), Assert.ContainsSingle(signals));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ADoorHidesWhoeverIsBehindItUntilItOpensOrBecomesGlass(bool isGlass)
    {
        const ulong Door = 1;
        BoxShape shape = new(new Vector3(4, 4, 0.2f), Quaternion.Identity);
        Vector3 center = new(0, 1, 2);
        _level.Set(Door, shape, center);
        _ = CreateAt(0, 0, new Sight(10));
        _ = CreateAt(0, 5);
        Run(2);
        AssertTold();
        _level.Set(Door, shape, center, isClosed: isGlass, SolidFor.Shots);
        Run(0.5f);
        AssertTold("0 noticed 1 by ai:sight at 5, seen");
    }

    [TestMethod]
    public void OneTurnsOnTheHealerAndAnotherOnWhoeverStruckHardest()
    {
        EntityId hater = CreateAt(0, 0, new Sight(10));
        EntityId brute = CreateAt(1, 0, new Sight(10));
        EntityId fighter = CreateAt(0, 5);
        EntityId healer = CreateAt(0, 6);
        _hidden.UnionWith([hater, brute]);
        _world.Request(_life.Harm, new Harm(fighter, 60));
        Run(1);
        _world.Request(_life.Harm, new Harm(hater, 30) { Source = fighter });
        _world.Request(_life.Harm, new Harm(brute, 30) { Source = fighter });
        _world.Request(_life.Heal, new Heal(fighter, 20) { Source = healer });
        Run(0.05f);
        Assert.AreEqual(100, Known(hater, healer).Threat, 1e-6);
        Assert.AreEqual(30, Known(hater, fighter).Threat, 1e-6);
        Assert.AreEqual(20, Known(brute, healer).Threat, 1e-6);
        Assert.AreEqual(30, Known(brute, fighter).Threat, 1e-6);

        // Behind a wall the fighter is still known, but nobody sees who heals them.
        _wall.Z = 3;
        Run(1);
        EntityId other = CreateAt(0, 7);
        _world.Request(_life.Heal, new Heal(fighter, 20) { Source = other });
        Run(0.05f);
        Assert.IsFalse(Known(hater, fighter).IsSeen);
        Assert.IsFalse(_awareness.TryGetKnown(_world.View, hater, other, out _));
    }

    [TestMethod]
    public void WhoeverHealsSeveralAtOnceIsNoticedOnceWithAllOfIt()
    {
        EntityId observer = CreateAt(0, 0, new Sight(10));
        EntityId[] fighters = [CreateAt(0, 5), CreateAt(1, 5), CreateAt(2, 5)];
        EntityId unseen = CreateAt(0, 15);
        EntityId healer = CreateAt(0, 6);
        _hidden.UnionWith([observer, healer]);
        foreach (EntityId who in (EntityId[])[.. fighters, unseen])
        {
            _world.Request(_life.Harm, new Harm(who, 60));
        }
        Run(1);
        List<EntityId> rose = [];
        _world.Events.Listen<ThreatRose>(told => rose.Add(told.Event.Other));
        foreach (EntityId who in (EntityId[])[.. fighters, unseen])
        {
            _world.Request(_life.Heal, new Heal(who, 10) { Source = healer });
        }
        _world.Step();
        _world.Events.Deliver();
        Assert.AreEqual(150, Known(observer, healer).Threat, 1e-6);
        Assert.AreSequenceEqual([healer], rose);
    }

    [TestMethod]
    public void WhoeverDiesIsForgottenByEachInTheOrderInWhichTheyCameToKnowThem()
    {
        EntityId late = CreateAt(0, 0);
        EntityId early = CreateAt(0, 10, new Sight(10));
        EntityId victim = CreateAt(0, 5);
        _hidden.UnionWith([late, early]);
        Run(0.5f);
        _world.Attach(late, new Sight(10));
        Run(0.5f);
        AssertTold("1 noticed 2 by ai:sight at 5, seen", "0 noticed 2 by ai:sight at 5, seen");

        _world.Request(_life.Harm, new Harm(victim, 200));
        Run(0.05f);
        AssertTold("1 forgot 2 at 5", "0 forgot 2 at 5");
        Assert.IsFalse(_awareness.TryGetKnown(_world.View, early, victim, out _));
    }

    [TestMethod]
    public void ADeathOfWhichManyKnowIsNoChangeForEachOfThem()
    {
        const int Many = 40;
        (List<EntityId> observers, EntityId victim) = CreateWhoSeesOne(Many);
        string[] order = [.. _told.Select(static told => told.Split(' ')[0])];
        Assert.HasCount(Many, order);
        _told.Clear();

        _world.Request(_life.Harm, new Harm(victim, 200));
        _world.Profiler.Enabled = true;
        _world.Step();
        PartReading[] parts = new PartReading[_world.Profiler.Parts];
        _world.Profiler.Read(parts);
        AssertTold([.. order.Select(static observer => $"{observer} forgot {Many} at 5")]);
        // Those who look in this step are among them.
        long changes = parts.Where(static part => part.Group == PartGroup.Operation && part.Name.StartsWith("ai:", StringComparison.Ordinal)).Sum(static part => part.Calls);
        Assert.IsLessThan(Many / 2, changes);
        Assert.IsFalse(observers.Exists(observer => Knows(observer, victim)));
    }

    [TestMethod]
    public void WhoeverGoesBeforeTheyHearOfADeathKeepsNobodyElseFromForgetting()
    {
        const int Many = 40;
        (List<EntityId> observers, EntityId victim) = CreateWhoSeesOne(Many);
        EntityId[] order = [.. _told.Select(told => observers[int.Parse(told.Split(' ')[0], CultureInfo.InvariantCulture)])];
        _told.Clear();
        _world.Attach(order[0], new Remover(order[20]));

        _world.Request(_life.Harm, new Harm(victim, 200));
        _world.Step();
        Assert.IsFalse(_world.View.Exists(order[20]));
        AssertTold([.. order.Where(observer => observer != order[20]).Select(observer => $"{observers.IndexOf(observer)} forgot {Many} at 5")]);
    }

    private (List<EntityId> Observers, EntityId Victim) CreateWhoSeesOne(int many)
    {
        List<EntityId> observers = [];
        for (int index = 0; index < many; index++)
        {
            observers.Add(CreateAt(index * 0.1f, 0, new Sight(10)));
        }
        _hidden.UnionWith(observers);
        EntityId victim = CreateAt(0, 5);
        Run(1);
        return (observers, victim);
    }

    [TestMethod]
    public void TheDeadAreNotNoticedAgain()
    {
        EntityId observer = CreateAt(0, 0, new Sight(10));
        EntityId victim = CreateAt(0, 5);
        Run(0.5f);
        AssertTold("0 noticed 1 by ai:sight at 5, seen");

        _world.Request(_life.Harm, new Harm(victim, 200));
        Run(1);
        AssertTold("0 forgot 1 at 5");
        Assert.IsFalse(_awareness.TryGetKnown(_world.View, observer, victim, out _));
    }

    [TestMethod]
    public void WhoeverIsAwayDoesNotTurnOnAHealer()
    {
        EntityId observer = CreateAt(0, 0, new Sight(10));
        EntityId fighter = CreateAt(0, 5);
        EntityId healer = CreateAt(0, 6);
        _hidden.Add(healer);
        _world.Request(_life.Harm, new Harm(fighter, 60));
        Run(0.5f);
        AssertTold("0 noticed 1 by ai:sight at 5, seen");

        _world.Leave(observer);
        _world.Request(_life.Heal, new Heal(fighter, 20) { Source = healer });
        Run(0.05f);
        Assert.IsFalse(_awareness.TryGetKnown(_world.View, observer, healer, out _));
    }

    [TestMethod]
    public void WhoeverForgetsSomebodyNoLongerCountsAsKnowingThem()
    {
        _ = CreateAt(0, 0, new Sight(10));
        EntityId other = CreateAt(0, 5);
        Run(0.5f);
        Put(other, 0, 20);
        Run(4);
        AssertTold("0 noticed 1 by ai:sight at 5, seen", "0 lost sight of 1 at 5", "0 forgot 1 at 5");

        _ = CreateAt(0, 25, new Sight(10));
        Run(0.5f);
        Assert.AreEqual(1, CountKnownBy(other));
    }

    [TestMethod]
    public void ThoseWhoKnewSomebodyAndAreGoneDoNotPileUp()
    {
        EntityId hero = CreateAt(0, 5);
        for (int foe = 0; foe < 300; foe++)
        {
            EntityId gone = CreateAt(0, 0, new Rumor(hero, NoticedBy.Friend));
            _world.Step();
            Assert.IsTrue(_awareness.TryGetKnown(_world.View, gone, hero, out _));
            _world.Remove(gone);
        }
        _world.Step();

        Assert.IsLessThan(10, CountKnownBy(hero));
    }

    [TestMethod]
    public void WhoeverIsRemovedIsNoLongerKnownAndGoesWithoutAWord()
    {
        EntityId observer = CreateAt(0, 0);
        EntityId[] others = [CreateAt(0, 1), CreateAt(0, 2), CreateAt(0, 3), CreateAt(0, 4)];
        foreach (EntityId other in others[..3])
        {
            _world.Attach(observer, new Rumor(other, new DefinitionId("smell")));
            Run(0.1f);
        }
        AssertTold("0 noticed 1 by smell at 1", "0 noticed 2 by smell at 2", "0 noticed 3 by smell at 3");

        _world.Remove(others[0]);
        Run(0.05f);
        Assert.IsFalse(_awareness.TryGetKnown(_world.View, observer, others[0], out _));
        _world.Attach(observer, new Rumor(others[3], new DefinitionId("smell")));
        Run(0.05f);
        AssertTold("0 noticed 4 by smell at 4");
        Assert.IsTrue(_awareness.TryGetKnown(_world.View, observer, others[1], out _));
    }

    [TestMethod]
    public void WhenTheMostAreKnownSightKeepsTheNearestAndSettles()
    {
        _ = CreateAt(0, 0, new Sight(10));
        _ = CreateAt(0, 2);
        _ = CreateAt(0, 3);
        _ = CreateAt(0, 4);
        _ = CreateAt(0, 5);
        Run(0.5f);
        AssertTold("0 noticed 1 by ai:sight at 2, seen", "0 noticed 2 by ai:sight at 3, seen", "0 noticed 3 by ai:sight at 4, seen");
        Run(2);
        AssertTold();
    }

    [TestMethod]
    public void TheFirstNoticeInAWorldHearsOfADeathThatItLeadsTo()
    {
        EntityId observer = CreateAt(0, 0, new Sight(10), new Killer());
        EntityId victim = CreateAt(0, 5);
        Run(0.5f);
        AssertTold("0 noticed 1 by ai:sight at 5, seen", "0 forgot 1 at 5");
        Assert.IsFalse(_awareness.TryGetKnown(_world.View, observer, victim, out _));
    }

    [TestMethod]
    public void APlaceWithoutWhoIsNotSeenEvenIfItWasSeen()
    {
        EntityId observer = CreateAt(0, 0);
        _world.Attach(observer, new Rumor(default, NoticedBy.Sight) { Place = At(0, 7) });
        Run(2.9f);
        AssertTold("0 noticed nobody by ai:sight at 7");
        Run(0.2f);
        AssertTold("0 forgot nobody at 7");
    }

    [TestMethod]
    public void WhoeverIsNoticedWhenTheMostAreKnownTakesThePlaceOfTheStalest()
    {
        EntityId observer = CreateAt(0, 0);
        EntityId[] others = [CreateAt(0, 1), CreateAt(0, 2), CreateAt(0, 3), CreateAt(0, 4)];
        foreach (EntityId other in others)
        {
            _world.Attach(observer, new Rumor(other, new DefinitionId("smell")));
            Run(0.1f);
        }
        AssertTold("0 noticed 1 by smell at 1", "0 noticed 2 by smell at 2", "0 noticed 3 by smell at 3", "0 forgot 1 at 1", "0 noticed 4 by smell at 4");
    }

    [TestMethod]
    public void AFriendInSightIsAlarmedWithoutAGroupAndTellsNobodyElse()
    {
        EntityId watcher = CreateAt(0, 0, new Sight(10));
        EntityId friend = CreateAt(0, -6, new Sight(4));
        EntityId next = CreateAt(0, -9, new Sight(4));
        _ = CreateAt(0, 5);
        _alarmed.UnionWith([friend, next]);
        _hidden.UnionWith([watcher, friend, next]);
        _wall.Z = -8;
        Run(0.5f);
        AssertTold("0 noticed 3 by ai:sight at 5, seen", "1 noticed 3 by ai:friend at 5");
    }

    [TestMethod]
    public void AlarmsOfMoreThanHaveATurnInAStepComeSoonAfter()
    {
        int most = new TurnOptions().Least;
        List<(EntityId Watcher, EntityId Friend, EntityId Enemy)> all = [];
        for (int index = 0; index < most + 6; index++)
        {
            all.Add((CreateAt(index * 40, 0, new Sight(10)), CreateAt(index * 40, -6), CreateAt(index * 40, 20)));
        }
        _alarmed.UnionWith(all.Select(static one => one.Friend));
        all.ForEach(one => _world.Request(_life.Harm, new Harm(one.Watcher, 1) { Source = one.Enemy }));
        for (int step = 0; step < 5 && CountWarned() == 0; step++)
        {
            _world.Step();
        }
        Assert.AreEqual(most, CountWarned());
        _world.Step();
        Assert.AreEqual(all.Count, CountWarned());

        int CountWarned() => all.Count(one => Knows(one.Friend, one.Enemy));
    }

    [TestMethod]
    public void AFriendHearsTheSameAlarmOfSeveralOnceInAStep()
    {
        EntityId[] watchers = [CreateAt(0, 0, new Sight(10)), CreateAt(1, 0, new Sight(10)), CreateAt(2, 0, new Sight(10))];
        EntityId friend = CreateAt(0, -6);
        EntityId enemy = CreateAt(0, 5);
        _alarmed.Add(friend);
        _hidden.UnionWith([.. watchers, friend]);
        Array.ForEach(watchers, watcher => _world.Leave(watcher));
        _world.Step();
        // They look at once, all in the same step.
        Array.ForEach(watchers, watcher => _world.Return(watcher));
        _world.Step();
        Assert.IsFalse(Knows(friend, enemy));

        _world.Profiler.Enabled = true;
        _world.Step();
        Assert.AreEqual(NoticedBy.Friend, Known(friend, enemy).How);
        // Each asks for the alarm, and one of them tells it.
        Assert.AreEqual(watchers.Length + 1, _world.Profiler.Report().Parts.Single(static part => part.Group == PartGroup.Operation && part.Name == "ai:remember").Calls);
    }

    [TestMethod]
    public void ADistanceThatMattersIsToldOnceWithAMargin()
    {
        _ = CreateAt(0, 0, new Sight(20) { Near = 5 }, new Nose());
        EntityId other = CreateAt(0, 4);
        Run(0.5f);
        AssertTold("0 noticed 1 by ai:sight at 4, seen", "1 is near");
        for (int i = 0; i < 6; i++)
        {
            Put(other, 0, i % 2 == 0 ? 5.7f : 5.2f);
            Run(0.5f);
        }
        AssertTold();
        Put(other, 0, 6.5f);
        Run(0.5f);
        AssertTold("1 is far");
    }

    [TestMethod]
    [DoNotParallelize]
    public void LookingLeavesNoGarbageWhileNothingChanges()
    {
        EntityId observer = CreateAt(0, 0, new Sight(10));
        EntityId other = CreateAt(0, 5);
        for (int step = 0; step < 200; step++)
        {
            _world.Step();
        }
        _ = _awareness.TryGetKnown(_world.View, observer, other, out _);
        RuntimeTrace trace = new(100);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 100; step++)
        {
            trace.Begin(step);
            _world.Step();
            _ = _awareness.TryGetKnown(_world.View, observer, other, out _);
            trace.End(step);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(0, allocated, trace.DescribeAllocations());
    }

    // A game can notice by degrees with the public questions.
    [TestMethod]
    public void AGameCanNoticeByDegrees()
    {
        EntityId guard = CreateAt(0, 0, new Wary());
        EntityId thief = CreateAt(0, 5);
        Run(0.5f);
        _wall.Z = 2;
        Run(0.5f);
        _wall.Z = null;
        Run(0.9f);
        AssertTold();
        Run(0.2f);
        AssertTold("0 noticed 1 by meter at 5");
        Assert.IsTrue(_awareness.TryGetKnown(_world.View, guard, thief, out _));
    }

    private static NavigationPlace At(float x, float z) => new(new(x, 0, z));

    private EntityId CreateAt(float x, float z, params RuleParameters[] rules)
    {
        EntityId body = _world.Create(new NewEntity
        {
            States = [_life.WithFull()],
            Body = new CylinderShape(0.4f, 1.8f),
            Place = At(x, z),
            Rules = [.. rules, new Ear()],
        });
        _world.Land();
        _bodies.Add(body);
        return body;
    }

    private void Put(EntityId body, float x, float z) => _world.PutBodies([new(body, At(x, z))]);

    private KnownOther Known(EntityId observer, EntityId other)
    {
        Assert.IsTrue(_awareness.TryGetKnown(_world.View, observer, other, out KnownOther known));
        return known;
    }

    private bool Knows(EntityId observer, EntityId other) => _awareness.TryGetKnown(_world.View, observer, other, out _);

    private void Run(float seconds)
    {
        for (int step = 0; step < MathF.Round(seconds * TicksPerSecond); step++)
        {
            _world.Step();
            SaveAndLoad();
        }
    }

    private void SaveAndLoad()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray(), physics: new(_level));
        _world.ThrowsOnRuleError = true;
    }

    // Read from a save, since the list belongs to the awareness.
    private int CountKnownBy(EntityId of)
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        using JsonDocument saved = JsonDocument.Parse(json.ToArray());
        foreach (JsonElement list in saved.RootElement.GetProperty("states").GetProperty("ai:known-by").GetProperty("lists").EnumerateArray())
        {
            if ((int)(list[0].GetUInt64() >> 32) == of.GetHashCode())
            {
                return list.GetArrayLength() - 1;
            }
        }
        return 0;
    }

    private void AssertTold(params string[] expected)
    {
        Assert.AreSequenceEqual(expected, _told);
        _told.Clear();
    }
}
