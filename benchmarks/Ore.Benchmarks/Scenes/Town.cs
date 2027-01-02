// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.AI.Routines;
using Ore.AI.Targets;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Scenes;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Physics.Bepu;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.TimeOfDay;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>Three quarters of a town in which a day takes three minutes. Pairs of people share a bench by turns and a seat at the inn on every other day, and sleep in beds of their own. A hero
/// walks from quarter to quarter, so that the others fall asleep and are let go, and now and then the clock jumps to the morning. Each quarter has a watchman on a round that begins again
/// and again, and a supper at an hour, with a guest who is made for it.</summary>
public sealed class Town : IScene
{
    private const int Quarters = 3;
    private const float Width = 32;
    private const int StopEverySteps = 500;
    private const int JumpEverySteps = 4700;
    private const float SeenWithin = 16;

    private const string Entities = """
        [
          { "id": "person", "body": { "radius": 0.4, "height": 1.8 } },
          { "id": "villager", "inherits": "person", "rules": {
              "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:keep-near", "distance": 0.5, "within": 0.3, "speed": 3 }] },
              "sleeps": { "rule": "statuses:active", "status": "asleep", "while": "owner.in_place and day_part == night" },
              "works": { "rule": "statuses:active", "status": "working", "while": "owner.in_place and day_part == day" } } }
        ]
        """;

    private static readonly DefinitionId Hero = new("hero");
    private static readonly DefinitionId Gate = new("gate");

    private readonly Setup _setup;
    private readonly List<string> _wanted = [];
    private BepuSpatialIndexProvider _indexes = null!;
    private WorldRegions _regions = null!;
    private Journeys _journeys = null!;
    private EntityId _hero;
    private int _steps;
    private int _loaded;
    private int _letGo;
    private int _arrived;
    private int _toBed;
    private int _jumps;
    private int _finished;
    private int _brokenOff;

    private sealed record Setup(RuleSchema Schema, EntityDefinitions Entities, RegionMap Map, Levels Levels, Arrivals Arrivals, WorldClock Clock, LevelTriggers Triggers, FactDefinition InPlace, FactDefinition Rounds, FactDefinition Suppers);

    private Town(Setup setup, int seed)
    {
        _setup = setup;
        World = SceneParts.Open(setup.Schema, seed, out BepuSpatialIndexProvider indexes);
        Begin(indexes);
        Arrive([World.Create(setup.Entities.Make(new DefinitionId("person"), new NavigationPlace(default)) with { Name = Hero })], Gate);
    }

    public World World { get; private set; }

    /// <summary>What has happened since the scene was made, to see that it does what it is for.</summary>
    public string Happened
    {
        get
        {
            List<EntityId> people = [];
            World.View.FindRules<Routine>(people);
            return $"day {_setup.Clock.Read(World.View).Day}, {_jumps} jumps of the clock, {_arrived} arrivals at a place of a routine, {_toBed} of them in bed at night, {people.Count} routines, "
                + $"{people.Count(rule => World.View.IsAway(World.View.GetOwner(rule)))} of them away, {_loaded} quarters come and {_letGo} let go, {_finished} scenes finished and {_brokenOff} broken off, "
                + $"{World.View.GetFact(_setup.Rounds)} rounds of the watch, {World.View.GetFact(_setup.Suppers)} suppers";
        }
    }

    public static Town Create(int people, int seed = 1)
    {
        int pairs = Math.Max(1, people / (2 * Quarters));
        MemoryContentFiles files = new()
        {
            ["arrivals/q1.json"] = """[{ "id": "gate", "at": [0, 0, 0] }]""",
            ["entities/all.json"] = Entities,
            ["facts/all.json"] = """[{ "id": "rounds", "type": "number" }, { "id": "suppers", "type": "number" }]""",
            ["statuses/all.json"] = """[{ "id": "asleep" }, { "id": "working" }]""",
        };
        for (int quarter = 0; quarter < Quarters; quarter++)
        {
            AddQuarter(files, quarter, pairs);
        }
        GameSetup setup = new(files);
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        rules.AddGroups(new GroupOptions());
        rules.AddMovement(SceneParts.Movement);
        ActorOrders orders = rules.AddOrders(SceneParts.Orders);
        setup.AddOrderCommands(orders);
        setup.AddClocks();
        Life life = rules.AddLife(new StandardLife());
        setup.AddStatuses();
        static bool Never(WorldView world, EntityId one, EntityId other) => false;
        Awareness awareness = rules.AddAwareness(new AwarenessOptions { Life = life, CanNotice = Never });
        Brains brains = setup.AddBrain(new BrainOptions { Life = life, Awareness = awareness, Orders = orders, IsHostile = Never, MakeAttack = static (world, _, target) => new MoveTo(new Walk(world.GetPlace(target), 3)) });
        RegionMap map = setup.AddPieces();
        Arrivals arrivals = setup.AddArrivals(map);
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [life.WithFull()] });
        Levels levels = setup.AddLevels(entities, pieces: map);
        WorldClock clock = setup.AddWorldClock(new ClockOptions { MinutesPerDay = 3, StartsAt = 5, Parts = [new("morning", 6), new("day", 9), new("evening", 18), new("night", 21)] });
        GameRoutines routines = setup.AddRoutines(brains, new RoutineOptions
        {
            Clock = clock,
            Levels = levels,
            Regions = map,
            MayBeSeen = static (world, point) => world.TryFind(Hero, out EntityId hero) && world.TryGetPlace(hero, out NavigationPlace own) && Vector3.Distance(own.Position, point) < SeenWithin,
        });
        LevelTriggers triggers = setup.AddTriggers(new TriggerOptions
        {
            Levels = levels,
            Clock = clock,
            Kinds = new Dictionary<string, Func<WorldView, EntityId, bool>> { ["party"] = static (world, who) => world.TryGetName(who, out DefinitionId name) && name == Hero },
        });
        setup.AddScenes(new SceneOptions { Levels = levels });
        RuleSchema schema = SceneParts.Build(setup, "town");
        return new Town(new(schema, entities, map, levels, arrivals, clock, triggers, routines.InPlace, setup.Facts["rounds"], setup.Facts["suppers"]), seed);
    }

    /// <summary>Takes a save at a waypoint and goes on in a new world from it.</summary>
    public void LoadAgain()
    {
        if (!World.TrySettle())
        {
            throw new InvalidOperationException("The town does not settle for a save.");
        }
        WaypointSave save = WaypointSave.FromJson(WaypointSave.Take(World, _setup.Entities, Party.Of(World.View, _hero), Gate).ToJson());
        Dispose();
        World = SceneParts.Open(_setup.Schema, save.World, out BepuSpatialIndexProvider indexes);
        Begin(indexes);
        Arrive(save.Party.CreateIn(World, _setup.Entities).Members, save.Arrival);
    }

    public void Dispose()
    {
        _journeys.Dispose();
        _regions.Dispose();
        _indexes.Dispose();
    }

    public void Replenish()
    {
        World.Land();
        World.Events.Deliver();
        UpdateRegions();
        _steps++;
        if (_steps % JumpEverySteps == 0)
        {
            World.Request(_setup.Clock.Pass, new PassTime(World.Entity) { Until = 6.5f });
        }
        // To and fro through the quarters.
        if (_steps % StopEverySteps == 0 && !_journeys.IsTravelling)
        {
            int stop = _steps / StopEverySteps % (2 * (Quarters - 1));
            World.Attach(_hero, new Walk(new NavigationPlace(new(MiddleOf(Math.Min(stop, (2 * (Quarters - 1)) - stop)), 0, 0)), speed: 5) { AllowsPartialPath = true });
        }
    }

    private void Begin(BepuSpatialIndexProvider indexes)
    {
        _indexes = indexes;
        _setup.Clock.Begin(World);
        _setup.Triggers.Begin(World);
        World.Events.Listen<FactChanged>(told =>
        {
            if (told.Event.Fact == _setup.InPlace && told.Event.After == 1)
            {
                _arrived++;
                _toBed += _setup.Clock.Read(World.View).Part == "night" ? 1 : 0;
            }
        });
        World.Events.Listen<ClockChanged>(told => _jumps += told.Event.IsJump ? 1 : 0);
        World.Events.Listen<SceneEnded>(told => _ = told.Event.How == SceneEnd.Finished ? _finished++ : _brokenOff++);
        _regions = new WorldRegions(World, _setup.Map, _setup.Levels, new RegionOptions
        {
            Awake = ReachShape.Round(SeenWithin + 2),
            Regions = new(ReachShape.Round(10), ReachShape.Round(14), KeptSeconds: 2, RecheckDistance: 0.5f),
            // The watchmen and the places are made again from what is kept of them.
            Away = static (world, who) => world.TryGetName(who, out DefinitionId name) && name.Value.StartsWith("villager", StringComparison.Ordinal) ? DepartureDelay.Never : new DepartureDelay(1),
        });
        _journeys = new Journeys(World, _regions, _setup.Arrivals, new JourneyOptions());
    }

    private void Arrive(IReadOnlyList<EntityId> party, DefinitionId at)
    {
        _hero = party[0];
        World.Land();
        _journeys.Bring(party, at);
        _regions.AddSource(_hero);
        UpdateRegions();
    }

    // The ground is always there, so a quarter that is wanted has come at once.
    private void UpdateRegions()
    {
        _wanted.Clear();
        _wanted.AddRange(_regions.WantedRegions);
        _wanted.AddRange(_regions.RegionsToBring);
        foreach (string quarter in _wanted)
        {
            if (!_regions.IsLoaded(quarter))
            {
                _regions.MarkLoaded(quarter);
                _loaded++;
            }
        }
        while (_regions.TryLetGo(static _ => false, out _))
        {
            _letGo++;
        }
        _regions.Update();
        _journeys.Update();
    }

    private static float MiddleOf(int quarter) => (quarter - ((Quarters - 1) / 2f)) * Width;

    private static void AddQuarter(MemoryContentFiles files, int quarter, int pairs)
    {
        float middle = MiddleOf(quarter);
        string q = $"q{quarter}";
        string link = quarter + 1 < Quarters ? $$""", "links": [{ "to": "q{{quarter + 1}}", "at": [{{middle + (Width / 2)}}, 0, 0] }]""" : "";
        files[$"pieces/{q}.json"] = $$"""[{ "id": "{{q}}", "min": [{{middle - (Width / 2)}}, -1, -16], "max": [{{middle + (Width / 2)}}, 6, 16]{{link}} }]""";

        List<string> things =
        [
            $$"""{ "id": "watchman_{{q}}", "what": "person", "at": [{{middle - 5}}, 0, 7.5] }""",
            Spot("square", middle, 0, size: 6), Spot("left", middle - 5, 7.5f), Spot("right", middle + 5, 7.5f), Spot("fire", middle - 1, 6), Spot("log", middle + 1, 6),
        ];
        for (int pair = 0; pair < pairs; pair++)
        {
            float x = middle - 12 + (24 * (pair + 0.5f) / pairs);
            things.Add(Spot($"bench_{pair}", x, -10));
            things.Add(Spot($"seat_{pair}", x, 3));
            things.Add(Villager($"a{pair}", x - 1, $$"""{ "at": 6, "thing": "bench_{{pair}}_{{q}}" }, { "at": 12, "place": [{{x - 1}}, 0, -4] }, { "at": 18, "thing": "seat_{{pair}}_{{q}}" }"""));
            things.Add(Villager($"b{pair}", x + 1, $$"""{ "at": 7, "place": [{{x + 1}}, 0, -4] }, { "at": 12, "thing": "bench_{{pair}}_{{q}}" }, { "at": 18, "thing": "seat_{{pair}}_{{q}}", "when": "day - 2 * floor(day / 2) == 0" }"""));
        }
        files[$"levels/{q}.json"] = "[" + string.Join(",\n", things) + "]";

        files[$"scenes/{q}.json"] = $$"""
            [{ "id": "watch_{{q}}", "whileAway": "waits", "roles": { "watchman_{{q}}": {} }, "steps": [{ "first": [
                 { "repeat": [{ "command": "walk", "who": "watchman_{{q}}", "to": "right_{{q}}", "speed": 4 }, { "command": "walk", "who": "watchman_{{q}}", "to": "left_{{q}}", "speed": 4 },
                              { "sets": [{ "fact": "rounds", "add": 1 }] }] },
                 { "wait": 13 }] }] },
             { "id": "supper_{{q}}", "roles": { "villager_a0_{{q}}": {}, "villager_b0_{{q}}": {}, "guest": { "what": "person", "at": [{{middle}}, 0, 7] } }, "waits": 3, "steps": [
                 { "all": [{ "command": "walk", "who": "villager_a0_{{q}}", "to": "fire_{{q}}", "speed": 3 }, { "command": "walk", "who": "villager_b0_{{q}}", "to": "log_{{q}}", "speed": 3 }] },
                 { "wait": 2 }, { "sets": [{ "fact": "suppers", "add": 1 }] }] }]
            """;
        files[$"triggers/{q}.json"] = $$"""
            [{ "id": "hero_comes_{{q}}", "on": [{ "entered": "square_{{q}}", "who": "party" }], "do": [{ "command": "play", "scene": "watch_{{q}}" }] },
             { "id": "night_comes_{{q}}", "when": "day_part == night", "do": [{ "command": "play", "scene": "watch_{{q}}" }] },
             { "id": "evening_comes_{{q}}", "on": [{ "hour": 19 }], "do": [{ "command": "play", "scene": "supper_{{q}}" }] }]
            """;

        string Spot(string name, float x, float z, int size = 1) => $$"""{ "id": "{{name}}_{{q}}", "volume": { "shape": { "kind": "box", "size": [{{size}}, 2, {{size}}], "facing": 0 } }, "at": [{{x}}, 0, {{z}}] }""";

        static string At(float x) => $"[{x}, 0, 12]";

        string Villager(string name, float x, string day) => $$"""
            { "id": "villager_{{name}}_{{q}}", "what": "villager", "at": {{At(x)}}, "rules": { "day": { "rule": "ai:routine", "entries": [{{day}}, { "at": 21, "place": {{At(x)}} }] } } }
            """;
    }
}
