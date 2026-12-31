// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Ore.AI.Decisions;
using Ore.AI.Routines;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Parties;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.TimeOfDay;
using Ore.Simulation.Volumes;

namespace Ore.AI.Tests.Routines;

/// <summary>A smith whose place in the level is neither the anvil nor the bed. An hour takes 60 seconds.</summary>
[TestClass]
public sealed class RoutineTests : IDisposable
{
    private const int TicksPerSecond = 10;
    private const float SeenWithin = 12;

    private static readonly Vector3 Anvil = new(10, 0, 0);
    private static readonly Vector3 Bed = new(-10, 0, 0);
    private static readonly Vector3 Well = new(0, 0, -10);
    private static readonly Vector3 Far = new(0, 0, 60);
    private static readonly Vector3 Barracks = new(15, 0, 20);
    private static readonly Vector3 Gate = new(15, 0, 60);

    private static readonly StackId Line = new("orders") { IsLine = true };

    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices = [new(-20, 0, -20), new(-20, 0, 80), new(20, 0, 80), new(20, 0, -20), new(100, 0, -20), new(100, 0, 20), new(120, 0, 20), new(120, 0, -20)],
            Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7],
            TriangleLayers = [1, 1, 1, 1],
        },
        new NavigationMeshSettings());

    private readonly HashSet<EntityId> _enemies = [];
    private Life _life = null!;
    private EntityDefinitions _entities = null!;
    private RuleSchema _schema = null!;
    private RegionMap _map = null!;
    private Levels _levels = null!;
    private Arrivals _arrivals = null!;
    private WorldClock _clock = null!;
    private FactNames _facts = null!;
    private Brains _brains = null!;
    private GameRoutines _routines = null!;
    private World _world = null!;
    private WorldRegions _regions = null!;
    private Journeys _journeys = null!;
    private Vector3 _player;
    private float? _sleepsFor;
    private float _reachOfRegions = 200;
    private float _leash = float.PositiveInfinity;
    private readonly List<string> _warnings = [];
    private EntityId _patient;

    private sealed record Tend : ChoiceSettings;

    private sealed record Tending : RuleParameters;

    private sealed class TendingRule : Rule<Tending>
    {
        protected override StackId? GetStack(Tending parameters) => Line;
    }

    private sealed class TendChoice(RoutineTests test) : Choice<Tend>
    {
        private readonly RoutineTests _test = test;

        protected override Chosen Choose(in DecisionContext context, Tend settings) =>
            _test._patient == default ? DecisionContext.No("all are well") : DecisionContext.Order(context.Present ?? new Tending(), _test._patient);
    }

    private sealed class Full : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed class Warnings(List<string> found) : ILogger<World>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                found.Add(formatter(state, exception));
            }
        }
    }

    private bool TryBuild(float startsAt, out IReadOnlyList<ContentProblem> problems, string bed = "-10, 0, 0", string neighbour = "")
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["pieces/all.json"] = """
                [{ "id": "village", "min": [-20, -1, -20], "max": [20, 6, 80], "apart": ["forest"] }]
                """,
            ["pieces/forest.json"] = """[{ "id": "clearing", "min": [100, -1, -20], "max": [120, 6, 20] }]""",
            ["arrivals/all.json"] = """[{ "id": "gate", "at": [0, 0, 60] }]""",
            ["arrivals/forest.json"] = """[{ "id": "clearing", "at": [110, 0, 0] }]""",
            ["facts/all.json"] = """[{ "id": "is_dry", "type": "flag" }]""",
            ["entities/all.json"] = """
                [{ "id": "party", "isGroup": true },
                 { "id": "person", "body": { "radius": 0.4, "height": 1.8 } },
                 { "id": "worker", "inherits": "person", "rules": {
                     "sight": { "rule": "ai:sight", "range": 8 },
                     "home": { "rule": "ai:home" },
                     "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:attack-threat" }, { "choice": "ai:keep-near", "distance": 0.5, "within": 0.3, "speed": 4 }] } } },
                 { "id": "sentry", "inherits": "worker", "rules": { "day": { "rule": "ai:routine", "while": "not is_dry", "entries": [{ "at": 7, "place": [15, 0, 20] }, { "at": 22, "place": [15, 0, 60] }] } } },
                 { "id": "watchman", "inherits": "sentry", "rules": {
                     "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:keep-near", "distance": 15, "within": 0.3, "speed": 4 }, { "choice": "ai:attack-threat" },
                         { "choice": "ai:keep-near", "distance": 0.5, "within": 0.3, "speed": 4 }] } } },
                 { "id": "medic", "inherits": "sentry", "rules": {
                     "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:keep-near", "distance": 15, "within": 0.3, "speed": 4 }, { "choice": "tend" }, { "choice": "ai:attack-threat", "within": 3 },
                         { "choice": "ai:keep-near", "distance": 0.5, "within": 0.3, "speed": 4 }] } } }]
                """,
            ["levels/village.json"] = $$"""
                [{ "id": "anvil_spot", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "at": [10, 0, 0], "facing": 2 },
                 { "id": "smith", "what": "worker", "at": [0, 0, 15], "rules": { "day": { "rule": "ai:routine", "entries": [
                     { "at": 7, "thing": "anvil_spot" },
                     { "at": 7, "place": [0, 0, -10], "when": "is_dry" },
                     { "at": 22, "place": [{{bed}}], "facing": -1 }] } } }{{neighbour}}]
                """,
        });
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        _life = rules.AddLife(new Full());
        rules.AddGroups(new GroupOptions());
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 3,
                BlockedSeconds = 6,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.2f,
                NearGoalSeconds = 1.5f,
            },
            AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = Line });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions { Life = _life, CanNotice = (_, one, other) => _enemies.Contains(one) != _enemies.Contains(other) });
        _brains = setup.AddBrain(new BrainOptions
        {
            Life = _life,
            Awareness = awareness,
            Orders = orders,
            IsHostile = (_, one, other) => _enemies.Contains(one) != _enemies.Contains(other),
            GetLeash = (_, _) => _leash,
            MakeAttack = static (view, _, target) => new MoveTo(new Walk(view.GetPlace(target), 4, 1)),
        });
        _brains.AddChoice("tend", new TendChoice(this));
        rules.AddRule("tending", 1, new TendingRule());
        setup.AddTransient();
        _map = setup.AddPieces();
        _arrivals = setup.AddArrivals(_map);
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        _levels = setup.AddLevels(_entities, pieces: _map);
        _clock = setup.AddWorldClock(new ClockOptions { MinutesPerDay = 24, StartsAt = startsAt });
        _routines = setup.AddRoutines(_brains, new RoutineOptions
        {
            Clock = _clock,
            Levels = _levels,
            Regions = _map,
            MayBeSeen = (_, point) => Vector3.Distance(point, _player) < SeenWithin,
        });
        _facts = setup.Facts;
        bool isBuilt = setup.TryBuild(out RuleSchema? schema, out problems);
        _schema = schema!;
        return isBuilt;
    }

    [MemberNotNull(nameof(_world))]
    private void Begin(float startsAt, Vector3 player)
    {
        Assert.IsTrue(TryBuild(startsAt, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        UseWorld(NewWorld(), player);
    }

    private World NewWorld() => new(_schema, TicksPerSecond, seed: 1, navigator: new DotRecastNavigator(Floor), logger: new Warnings(_warnings));

    [MemberNotNull(nameof(_world))]
    private void UseWorld(World world, Vector3 player)
    {
        Dispose();
        _world = world;
        _world.ThrowsOnRuleError = true;
        _clock.Begin(_world);
        _regions = new WorldRegions(_world, _map, _levels, new RegionOptions
        {
            Awake = ReachShape.Round(SeenWithin + 2),
            Regions = new(ReachShape.Round(_reachOfRegions), ReachShape.Round(_reachOfRegions * 1.5f), KeptSeconds: 2, RecheckDistance: 0.5f),
            Away = (_, _) => _sleepsFor is { } seconds ? new DepartureDelay(seconds) : DepartureDelay.Never,
        });
        _journeys = new Journeys(_world, _regions, _arrivals, new JourneyOptions());
        Move(player);
    }

    private void Move(Vector3 player)
    {
        _player = player;
        _regions.SetSource("player", player);
    }

    private void Step()
    {
        foreach (string region in _regions.WantedRegions.Where(region => !_regions.IsLoaded(region)).ToList())
        {
            _regions.MarkLoaded(region);
        }
        while (_regions.TryLetGo(static _ => false, out _))
        {
        }
        _regions.Update();
        _journeys.Update();
        _world.Step();
        _world.Events.Deliver();
    }

    private void Run(float seconds)
    {
        for (int step = 0; step < seconds * TicksPerSecond; step++)
        {
            Step();
        }
    }

    private EntityId Smith => _world.View.TryFind(new("smith"), out EntityId found) ? found : throw new AssertFailedException("There is no smith.");

    private bool IsInPlace(EntityId who) => _world.View.GetFact(_routines.InPlace, who) == 1;

    private void AssertStandsAt(Vector3 place)
    {
        Assert.IsLessThan(0.6f, Vector3.Distance(place, _world.View.GetPlace(Smith).Position));
        Assert.IsTrue(IsInPlace(Smith));
    }

    private void AssertAreAt(Vector3 place) => Assert.IsLessThan(0.6f, Vector3.Distance(place, PositionOf(Smith)));

    private void AssertIsUnderWay(Vector3 from, Vector3 to)
    {
        Vector3 at = _world.View.GetPlace(Smith).Position;
        Assert.IsTrue(Vector3.Distance(from, at) > 1 && Vector3.Distance(to, at) > 1, $"{at}");
        Assert.IsFalse(IsInPlace(Smith));
    }

    [TestMethod]
    public void WhoeverIsSeenWalksAtTheHourAndTurnsThere()
    {
        Begin(21.98f, new(0, 0, 1));
        Run(1);
        AssertStandsAt(Anvil);
        Assert.AreEqual(2, _world.View.GetFacing(Smith), 0.01f);
        Run(2.5f);
        AssertIsUnderWay(Anvil, Bed);

        Run(6);
        AssertStandsAt(Bed);
        Assert.AreEqual(-1, _world.View.GetFacing(Smith), 0.01f);
        Assert.AreEqual(0, Allocations.WhenWarm(_world.Step));
    }

    [TestMethod]
    public void AFightOnTheWayComesFirstAndTheyGoOnAfterIt()
    {
        Begin(21.98f, new(0, 0, 1));
        EntityId enemy = _world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(new(0, 0, 6))));
        _enemies.Add(enemy);
        Run(6);
        Assert.IsLessThan(2, Vector3.Distance(new(0, 0, 6), _world.View.GetPlace(Smith).Position));
        Assert.IsFalse(IsInPlace(Smith));

        _world.Request(_life.Kill, new Kill(enemy));
        Run(6);
        AssertStandsAt(Bed);
    }

    /// <summary>One who walks 40 m from the barracks to the gate at 22 and may be led 15 m away, by the game or by the first choice of their brain.</summary>
    private EntityId MakeGuard(bool hasLeashOfGame, float startsAt)
    {
        _leash = hasLeashOfGame ? 15 : float.PositiveInfinity;
        Begin(startsAt, Barracks);
        EntityId guard = _world.Create(_entities.Make(new DefinitionId(hasLeashOfGame ? "sentry" : "watchman"), new NavigationPlace(startsAt < 22 ? Barracks : Gate)));
        _regions.AddSource(guard);
        Run(1);
        return guard;
    }

    private EntityId MakeEnemy(Vector3 at)
    {
        EntityId enemy = _world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(at)));
        _enemies.Add(enemy);
        _regions.AddSource(enemy);
        return enemy;
    }

    private Vector3 PositionOf(EntityId who) => _world.View.GetPlace(who).Position;

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AFightHalfWayOnALongWayIsFoughtAndTheyGoOnAfterIt(bool hasLeashOfGame)
    {
        EntityId guard = MakeGuard(hasLeashOfGame, startsAt: 21.98f);
        Vector3 halfWay = new(15, 0, 40);
        EntityId enemy = MakeEnemy(halfWay);
        Run(9);
        Assert.IsLessThan(2, Vector3.Distance(halfWay, PositionOf(guard)));

        _world.Request(_life.Kill, new Kill(enemy));
        Run(8);
        Assert.IsLessThan(0.6f, Vector3.Distance(Gate, PositionOf(guard)));
        Assert.IsTrue(IsInPlace(guard));
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void WhoeverIsLedAwayGivesUpAtTheLeash(bool hasLeashOfGame, bool isOnTheWay)
    {
        EntityId guard = MakeGuard(hasLeashOfGame, isOnTheWay ? 21.98f : 23);
        EntityId enemy = MakeEnemy((isOnTheWay ? new Vector3(15, 0, 40) : Gate) - new Vector3(7.5f, 0, 0));
        Vector3? found = null;
        float farthest = 0;
        for (int step = 0; step < 40 * TicksPerSecond; step++)
        {
            Step();
            if (found is null && _brains.FindTarget(_world.View, guard) == enemy)
            {
                found = PositionOf(guard);
                _world.Attach(enemy, new MoveTo(new Walk(new NavigationPlace(PositionOf(enemy) with { X = -19 }), 3.5f, 0.5f)));
            }
            // The enemy runs along X, and the way to the gate leads along Z.
            farthest = Math.Max(farthest, found is { } from ? from.X - PositionOf(guard).X : 0);
        }

        Assert.IsTrue(farthest is > 12 and < 17, $"{farthest}");
        Assert.IsLessThan(0.6f, Vector3.Distance(Gate, PositionOf(guard)));
        Assert.IsTrue(IsInPlace(guard));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AfterAJumpOnlyWhoeverIsSeenWalks(bool isSeen)
    {
        Begin(12, new(0, 0, 1));
        Run(1);
        // Near enough that they stay awake.
        Move(isSeen ? new(0, 0, 1) : new(0, 0, 8));
        Run(1);
        Assert.IsFalse(_world.View.IsAway(Smith));

        _world.Request(_clock.Set, new SetHour(_world.Entity, 23));
        Run(1);

        if (isSeen)
        {
            AssertIsUnderWay(Anvil, Bed);
        }
        else
        {
            AssertStandsAt(Bed);
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void WhoeverSleepsOrIsMadeIsWhereTheyBelongBeforeAnybodySeesThem(bool isMadeWhileThePlayerIsThere)
    {
        // Both the bed and the place in the level are in sight.
        Vector3 between = new(-5, 0, 8);
        Begin(isMadeWhileThePlayerIsThere ? 23 : 21.98f, isMadeWhileThePlayerIsThere ? between : Far);
        if (!isMadeWhileThePlayerIsThere)
        {
            Run(4);
            Assert.IsTrue(_world.View.IsAway(Smith));
            Move(between);
        }
        List<Vector3> seen = [];
        for (int step = 0; step < 20; step++)
        {
            Step();
            // What a picture goes by, from the first place to the second.
            foreach (BodyChange change in _world.BodyChanges)
            {
                if (_world.View.TryGetName(change.Body, out DefinitionId name) && name == new DefinitionId("smith"))
                {
                    seen.AddRange([change.PlaceBefore.Position, change.Place.Position]);
                }
            }
        }

        AssertStandsAt(Bed);
        Assert.IsNotEmpty(seen);
        Assert.IsTrue(seen.TrueForAll(static at => Vector3.Distance(at, Bed) < 0.6f), $"{seen[0]}");
    }

    [TestMethod]
    public void AnEntryCountsOnlyWhileItsConditionHolds()
    {
        Begin(12, new(0, 0, -1));
        Run(1);
        AssertStandsAt(Anvil);

        _world.SetFact(new SetFact(_facts["is_dry"], 1));
        Run(8);
        AssertStandsAt(Well);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AfterALoadTheyAreWhereTheyBelongUnlessTheyFollowALeader(bool isHired)
    {
        Begin(12, Anvil);
        Run(1);
        EntityId group = _world.Create(_entities.Make(new DefinitionId("party")));
        EntityId hero = _world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(Far)) with { Name = new("hero") });
        _world.Attach(hero, new Member(group));
        _world.Step();
        _regions.AddSource(hero);
        _world.SetLeader(new SetLeader(group, hero));
        if (isHired)
        {
            _world.Attach(Smith, new Member(group));
            Run(1);
            Assert.IsFalse(IsInPlace(Smith));
            _world.PutBodies([new(Smith, new NavigationPlace(Far + new Vector3(1, 0, 0)))]);
        }
        _world.Request(_clock.Set, new SetHour(_world.Entity, 23));
        Run(1);
        WaypointSave save = WaypointSave.FromJson(WaypointSave.Take(_world, _entities, Party.Of(_world.View, hero), new("gate")).ToJson());

        UseWorld(save.World.CreateWorld(_schema, navigator: new DotRecastNavigator(Floor)), Far);
        Party party = save.Party.CreateIn(_world, _entities);
        _journeys.Bring(party.Members, save.Arrival);
        _regions.AddSource(party.Members[0]);
        Run(4);

        if (isHired)
        {
            Assert.IsLessThan(5, Vector3.Distance(Far, _world.View.GetPlace(Smith).Position));
            Assert.IsFalse(IsInPlace(Smith));
        }
        else
        {
            AssertStandsAt(Bed);
        }
    }

    /// <summary>What still runs for whoever sleeps where they belong or can do nothing about it.</summary>
    private void AssertSmithSleepsForGood()
    {
        Assert.IsTrue(_world.View.IsAway(Smith));
        Assert.IsFalse(IsLookedAt());
        List<EntityId> keepers = [];
        _world.View.FindRules<KeepsAwake>(keepers);
        Assert.IsEmpty(keepers);
    }

    // Only a save shows the timer of the rule. That of their sight has the same name, and repeats.
    private bool IsLookedAt()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        return Regex.IsMatch(Encoding.UTF8.GetString(snapshot.ToJson()), """ "Name":"Look"[^}]*"IsRepeating":false """.Trim());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("sleeps on the way")]
    [DataRow("is left alone")]
    public void ASleeperWhosePlaceIsInSightWalksThere(string how)
    {
        Begin(6.96f, how == "sleeps on the way" ? new(-1, 0, 0) : Anvil);
        Run(1);
        AssertStandsAt(Bed);
        Assert.AreEqual(how != "sleeps on the way", _world.View.IsAway(Smith));
        Run(3);
        AssertIsUnderWay(Bed, Anvil);
        Assert.IsTrue(IsLookedAt());

        // From 14 m on they would be asleep.
        Move(how == "is left alone" ? Far : Anvil + new Vector3(8, 0, 0));
        Run(how == "is left alone" ? 2 : 0.5f);
        if (how != "is left alone")
        {
            AssertIsUnderWay(Bed, Anvil);
            Run(7);
        }
        AssertStandsAt(Anvil);
        Move(Far);
        Run(2);
        AssertSmithSleepsForGood();
    }

    [TestMethod]
    public void WhoeverFellAsleepInAFightIsPutAtTheHour()
    {
        Begin(21.9f, Anvil);
        Run(1);
        _enemies.Add(_world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(Anvil + new Vector3(0, 0, 5)))));
        Run(2);
        Assert.IsFalse(IsInPlace(Smith));
        Move(Far);
        Run(6);

        AssertStandsAt(Bed);
        AssertSmithSleepsForGood();
    }

    [TestMethod]
    public void WhosePlaceHasNoGroundYetIsPutOnceItsRegionIsLoaded()
    {
        _reachOfRegions = 30;
        Begin(21.9f, Anvil);
        Run(1);
        Move(new(110, 0, 0));
        Run(10);
        Assert.IsFalse(_regions.IsLoaded("all"));
        Assert.IsLessThan(1, Vector3.Distance(Anvil, PositionOf(Smith)));
        AssertSmithSleepsForGood();

        Move(new(0, 0, 75));
        Run(0.5f);
        Assert.IsTrue(_regions.IsLoaded("all"));
        AssertStandsAt(Bed);
        Run(1);
        AssertSmithSleepsForGood();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AJumpWhileTheyAreAwayForASceneCountsOnceTheyAreBack(bool isPlaceLeftInSight)
    {
        Begin(12, isPlaceLeftInSight ? Anvil : new(0, 0, 8));
        Run(1);
        AssertStandsAt(Anvil);
        EntityId smith = Smith;
        _world.Leave(smith);
        Run(1);
        _world.Request(_clock.Set, new SetHour(_world.Entity, 23));
        Run(2);
        _world.Return(smith);
        Run(1);
        AssertStandsAt(Bed);
    }

    [TestMethod]
    public void WhoeverIsKeptAwakeForTheWalkHoldsNoRegionAgainstAJourney()
    {
        Begin(6.96f, Anvil);
        EntityId hero = _world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(Anvil + new Vector3(0, 0, 3))));
        _regions.AddSource(hero);
        _regions.RemoveSource("player");
        Run(4);
        AssertIsUnderWay(Bed, Anvil);

        Assert.IsTrue(_journeys.TryBegin(hero, new("clearing"), out Refusal? why), why?.Reason);
        Run(3);
        Assert.AreEqual((false, false, true), (_journeys.IsTravelling, _regions.IsLoaded("all"), _regions.IsLoaded("forest")));
    }

    [TestMethod]
    public void WhatKeepsThemAwakeForTheWalkIsNotInASave()
    {
        Begin(6.96f, Anvil);
        EntityId hero = _world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(Anvil + new Vector3(0, 0, 3))) with { Name = new("hero") });
        Run(4);
        AssertIsUnderWay(Bed, Anvil);
        WaypointSave save = WaypointSave.FromJson(WaypointSave.Take(_world, _entities, Party.Of(_world.View, hero), new("gate")).ToJson());

        UseWorld(save.World.CreateWorld(_schema, navigator: new DotRecastNavigator(Floor)), Far);
        Run(4);
        AssertStandsAt(Anvil);
        AssertSmithSleepsForGood();
    }

    [TestMethod]
    public void WhoeverFellAsleepUnderAnOrderIsPut()
    {
        Begin(21.98f, Anvil);
        Run(0.5f);
        _world.Attach(Smith, new MoveTo(new Walk(new NavigationPlace(Well), 0.01f, 0.1f)));
        Run(3);
        AssertAreAt(Anvil);
        Move(Far);
        Run(2);
        AssertStandsAt(Bed);
        AssertSmithSleepsForGood();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ANewRoutineCountsForWhoeverSleeps(bool isTheSamePlace)
    {
        Begin(12, Far);
        Run(3);
        AssertStandsAt(Anvil);
        Vector3 place = isTheSamePlace ? Anvil : Well;
        _world.Attach(Smith, new Routine([new RoutineEntry(7, new NavigationPlace(place))]));
        Run(2);
        AssertStandsAt(place);
        AssertSmithSleepsForGood();
    }

    [TestMethod]
    public void NobodyLooksAgainAndAgainAtASleeperWhoIsNotPut()
    {
        Begin(21.98f, Far);
        Run(0.5f);
        _world.Attach(Smith, new Transient());
        Run(4);
        AssertAreAt(Anvil);
        AssertSmithSleepsForGood();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void BehindALoadingScreenAllArePutAtOnce(bool isBehindOne)
    {
        _reachOfRegions = 30;
        Begin(21.9f, Far);
        EntityId[] people = [.. Enumerable.Range(0, 15).Select(one =>
        {
            NewEntity made = _entities.Make(new DefinitionId("worker"), new NavigationPlace(new(one - 7, 0, 15)));
            Routine day = new([new(7, new NavigationPlace(new(one - 7, 0, 15))), new(22, new NavigationPlace(new(one - 7, 0, 30)))]);
            return _world.Create(made with { Rules = [.. made.Rules, day] });
        })];
        Run(1);
        Move(new(110, 0, 0));
        Run(10);
        Assert.IsFalse(_regions.IsLoaded("all"));
        if (isBehindOne)
        {
            _regions.MostMadeInAStep = int.MaxValue;
        }

        Move(new(0, 0, 75));
        while (!_regions.IsLoaded("all"))
        {
            Step();
        }
        Assert.AreEqual(isBehindOne, Array.TrueForAll(people, IsInPlace));
        Run(1);
        Assert.IsTrue(Array.TrueForAll(people, IsInPlace));
    }

    /// <summary>One who walks from the barracks to the gate, goes only for enemies within 3 m, and is led back by the first choice of their brain from 15 m on.</summary>
    private EntityId MakeMedic()
    {
        Begin(21.98f, Barracks);
        EntityId medic = _world.Create(_entities.Make(new DefinitionId("medic"), new NavigationPlace(Barracks)));
        _regions.AddSource(medic);
        return medic;
    }

    private void AssertGoesOnToTheGate(EntityId who, float seconds)
    {
        float farthest = 0;
        for (int step = 0; step < seconds * TicksPerSecond; step++)
        {
            Step();
            float gone = PositionOf(who).Z;
            Assert.IsGreaterThan(farthest - 1, gone);
            farthest = Math.Max(farthest, gone);
        }
        Assert.IsLessThan(0.6f, Vector3.Distance(Gate, PositionOf(who)));
    }

    [TestMethod]
    public void WhoeverGoesOnPastAnEnemyIsNotLedBackToTheFight()
    {
        EntityId medic = MakeMedic();
        EntityId enemy = MakeEnemy(new(15, 0, 25));
        Run(4);
        Assert.AreEqual(enemy, _brains.FindTarget(_world.View, medic));

        // Beside them for the rest of the way, in sight and too far to be attacked.
        _world.PutBodies([new(enemy, new NavigationPlace(new(9, 0, 25)))]);
        _world.Attach(enemy, new MoveTo(new Walk(new NavigationPlace(new(9, 0, 70)), 4, 0.5f)));
        Run(6.5f);
        _world.PutBodies([new(enemy, new NavigationPlace(PositionOf(medic) + new Vector3(0, 0, 2)))]);
        float before = PositionOf(medic).Z;
        Run(1);
        Assert.AreEqual(enemy, _brains.FindTarget(_world.View, medic));
        Assert.IsGreaterThan(before - 1, PositionOf(medic).Z);
        _world.Remove(enemy);
        AssertGoesOnToTheGate(medic, seconds: 8);
    }

    [TestMethod]
    public void WhoeverTendsAFriendIsInNoFight()
    {
        EntityId medic = MakeMedic();
        EntityId enemy = MakeEnemy(new(15, 0, 30));
        Run(5);
        Assert.AreEqual(enemy, _brains.FindTarget(_world.View, medic));
        _world.Remove(enemy);
        Run(5.5f);
        Assert.IsGreaterThan(45, PositionOf(medic).Z);

        _patient = _world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(new(18, 0, 60))));
        float before = PositionOf(medic).Z;
        Run(2);
        Assert.AreEqual(_patient, _brains.FindTarget(_world.View, medic));
        Assert.IsGreaterThan(before - 1, PositionOf(medic).Z);
        _world.Remove(_patient);
        _patient = default;
        AssertGoesOnToTheGate(medic, seconds: 8);

        _patient = _world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(new(18, 0, 55))));
        Run(2);
        Assert.AreEqual(_patient, _brains.FindTarget(_world.View, medic));
        Assert.IsTrue(IsInPlace(medic));
    }

    [TestMethod]
    [DataRow("put")]
    [DataRow("ordered")]
    [DataRow("without a routine")]
    public void WhoeverWasAwayFromThePlaceFightsOnTheWayBack(string how)
    {
        EntityId guard = MakeGuard(hasLeashOfGame: true, startsAt: 23);
        Assert.IsTrue(IsInPlace(guard));
        NavigationPlace away = new(Barracks);
        if (how == "without a routine")
        {
            _world.SetFact(new SetFact(_facts["is_dry"], 1));
            Run(1);
        }
        if (how == "ordered")
        {
            _world.Attach(guard, new MoveTo(new Walk(away, 8, 0.3f)));
            Run(5);
        }
        else
        {
            _world.PutBodies([new(guard, away)]);
        }
        EntityId enemy = MakeEnemy(new(15, 0, 35));
        _world.SetFact(new SetFact(_facts["is_dry"], 0));
        Run(6);
        Assert.AreEqual(enemy, _brains.FindTarget(_world.View, guard));
    }

    [TestMethod]
    [DataRow(20, "", false)]
    [DataRow(20, """{ "at": 21, "place": [5, 0, 5], "when": "is_dry" }, """, false)]
    [DataRow(8, "", true)]
    public void TwoWhoBelongToOnePlaceAtOneHourAreAProblem(int from, string inBetween, bool isFine)
    {
        string neighbour = $$"""
            , { "id": "neighbour", "what": "worker", "at": [0, 0, 5], "rules": { "day": { "rule": "ai:routine", "entries": [
                { "at": {{from}}, "place": [-10, 0, 0] }, {{inBetween}}{ "at": 22.5, "place": [5, 0, 5] }] } } }
            """;
        Assert.AreEqual(isFine, TryBuild(12, out IReadOnlyList<ContentProblem> problems, neighbour: isFine ? neighbour.Replace("22.5", "22", StringComparison.Ordinal) : neighbour));
        if (!isFine)
        {
            Assert.Contains("the same place", Assert.ContainsSingle(problems).Message);
        }
    }

    [TestMethod]
    public void ARegionThatRemovesThemIsWarnedOf()
    {
        _sleepsFor = 1;
        Begin(12, Anvil);
        Run(1);
        Assert.IsEmpty(_warnings);
        Move(Far);
        Run(3);
        Assert.Contains("RegionOptions.Away", Assert.ContainsSingle(_warnings));
    }

    [TestMethod]
    public void APlaceInAnotherRegionIsAProblem()
    {
        Assert.IsFalse(TryBuild(12, out IReadOnlyList<ContentProblem> problems, bed: "110, 0, 0"));
        Assert.Contains("another region", Assert.ContainsSingle(problems).Message);
    }

    public void Dispose()
    {
        _journeys?.Dispose();
        _regions?.Dispose();
    }
}
