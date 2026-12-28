// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.AI.Packs;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Bepu;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;
using Ore.Simulation.Stances;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>A party of four that walks up and down through four regions: a wood with a pack, a den with a nest and with strays who form a pack, a camp whose guards sleep until a
/// blow or an alarm wakes them, and a hall with a second pack and a trigger that waits until it is empty. Whoever has fallen is there again when the party comes back.</summary>
public sealed class Lair : IRegionScene
{
    /// <summary>How many there are while all of them live.</summary>
    public const int People = 24;

    private const int RegionCount = 4;
    private const float Width = 24;
    private const float Depth = 20;
    private const float Reach = 11;
    private const int OrdersEverySteps = 10;

    private const string Facts = """
        [{ "id": "sleep", "type": "choice", "of": "actor", "values": ["asleep", "rising", "awake"], "onlyRises": true },
         { "id": "emptied", "type": "number" }]
        """;

    private const string Skills = """
        [
          { "id": "bite", "targets": "enemy", "range": { "most": 1.2 }, "takesPlace": true, "windUp": 0.3, "recovery": 0.5,
            "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 2, "most": 5 }] } }] },
          { "id": "cut", "targets": "enemy", "range": { "most": 1.5 }, "takesPlace": true, "windUp": 0.3, "recovery": 0.4,
            "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 20, "most": 35 }] } }] }
        ]
        """;

    private const string Entities = """
        [
          { "id": "fighter", "body": { "radius": 0.4, "height": 1.8 }, "rules": {
            "sight": { "rule": "ai:sight", "range": 10 }, "known": { "rule": "abilities:known", "abilities": ["bite"] },
            "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities" }] } } },
          { "id": "hero", "inherits": "fighter", "rules": { "known": { "abilities": ["cut"] }, "brain": { "choices": [{ "choice": "ai:abilities", "within": 7 }] } } },
          { "id": "companion", "inherits": "hero", "rules": { "brain": { "choices": [
            { "choice": "ai:keep-near", "distance": 8, "speed": 5 }, { "choice": "ai:abilities", "within": 7 }, { "choice": "ai:keep-near", "distance": 2, "speed": 5 }] } } },
          { "id": "wolf", "inherits": "fighter" },
          { "id": "alpha", "inherits": "wolf", "marks": ["alpha"] },
          { "id": "stray", "inherits": "wolf", "rules": { "pack": { "rule": "ai:finds-pack", "what": "pack", "within": 12, "most": 4 } } },
          { "id": "watchman", "inherits": "fighter", "rules": { "calls": { "rule": "ai:calls-for-help", "range": 12 } } },
          { "id": "sleeper", "inherits": "fighter", "rules": {
            "sleeps": { "rule": "ai:dormant", "fact": "owner.sleep", "wakesOn": ["harm", "alarm"], "sets": { "rising": 0, "awake": 1 } },
            "sight": { "while": "owner.sleep == awake" }, "brain": { "while": "owner.sleep == awake" } } },
          { "id": "pack", "isGroup": true, "rules": {
            "stances": { "rule": "stances:offered", "of": ["guard", "alone", "scatter", "flee"] },
            "chosen": { "rule": "stances:chosen", "from": [
              { "stance": "scatter", "when": "seconds_since_fall < 1" },
              { "stance": "flee", "when": "fallen_share >= 0.5" },
              { "stance": "guard", "members": [{ "if": "has_mark(alpha)" }] },
              { "stance": "alone" }] } } }
        ]
        """;

    private const string Stances = """
        [
          { "id": "alone" },
          { "id": "scatter", "members": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
              { "choice": "ai:flee", "within": 6, "speed": 5, "way": { "distance": 6, "leastDistance": 2, "safeDistance": 6 } }] } } },
          { "id": "flee", "members": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
              { "choice": "ai:flee", "within": 10, "speed": 5, "way": { "distance": 8, "leastDistance": 3, "safeDistance": 8 } }, { "choice": "ai:abilities" }] } } },
          { "id": "guard",
            "group": {
              "formation": { "rule": "ore:formation", "places": [{ "right": -1, "behind": -2 }, { "right": 1, "behind": -2 }, { "right": 0, "behind": 2 }] },
              "faces": { "rule": "ai:faces-enemy" } },
            "members": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
              { "choice": "ai:keep-near", "distance": 8, "speed": 5 }, { "choice": "ai:abilities", "within": 5 }, { "choice": "ai:keep-near", "distance": 1, "speed": 3 }] } } }
        ]
        """;

    private const string Triggers = """
        [{ "id": "hall_emptied", "on": [{ "empty": "hall", "who": "foe" }], "sets": [{ "fact": "emptied", "add": 1 }] }]
        """;

    private static readonly NavigationMeshSettings MeshSettings = new();
    private static readonly string[] PartyIds = ["hero", "companion", "companion", "companion"];

    private readonly RuleSchema _schema;
    private readonly Game _game;
    private readonly Dictionary<string, NavigationMesh> _ground;
    private readonly List<EntityId> _party = [];
    private readonly List<EntityId> _sleepers = [];
    private readonly List<string> _wanted = [];
    private BepuSpatialIndexProvider _indexes = new();
    private DotRecastNavigator _navigator = new(MeshSettings);
    private WorldRegions _regions;
    private int _steps;
    private bool _goesBack;

    private Lair(RuleSchema schema, Game game, int seed)
    {
        (_schema, _game) = (schema, game);
        Dictionary<string, NavigationGeometry> geometry = [];
        for (int region = 0; region < RegionCount; region++)
        {
            float from = region * Width;
            geometry[$"r{region}"] = new()
            {
                Vertices = [new(from, 0, 0), new(from, 0, Depth), new(from + Width, 0, Depth), new(from + Width, 0, 0)],
                Triangles = [0, 1, 2, 0, 2, 3],
                TriangleLayers = [1, 1],
            };
        }
        _ground = NavigationMesh.BuildRegions(geometry, MeshSettings).ToDictionary(static mesh => mesh.Region);
        World = new World(schema, SceneParts.TicksPerSecond, (ulong)seed, navigator: _navigator, physics: new(SpatialIndexes: _indexes));
        _regions = OpenRegions();
    }

    private sealed record Game(Life Life, Brains Brains, EntityDefinitions Definitions, RegionMap Map, Levels Levels, FlagKind IsOfParty);

    public World World { get; private set; }

    public RegionUpdates Updates { get; } = new();

    /// <summary>How many lie there asleep now, also in a region where nobody is.</summary>
    public int Sleeping
    {
        get
        {
            World.View.FindRules<Dormant>(_sleepers);
            return _sleepers.Count;
        }
    }

    public static Lair Create(int seed = 1)
    {
        MemoryContentFiles files = new()
        {
            ["facts/all.json"] = Facts,
            ["abilities/all.json"] = Skills,
            ["entities/all.json"] = Entities,
            ["stances/all.json"] = Stances,
            ["triggers/all.json"] = Triggers,
            ["levels/r0.json"] = Level(
                Pack("wood", "alpha", 12, 10), Pack("wood", "wolf", 10, 8), Pack("wood", "wolf", 10, 12), Pack("wood", "wolf", 13, 12)),
            ["levels/r1.json"] = Level(
                """
                { "id": "nest", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "at": [30, 0, 14], "respawns": true, "rules": {
                  "spawner": { "rule": "entities:spawner", "what": "wolf", "alive": 3, "replacesAfter": 4, "gives": [{ "rule": "groups:belongs", "to": "den_pack", "what": "pack" }] } } }
                """,
                Placed("stray", 40, 5), Placed("stray", 43, 8), Placed("stray", 41, 12)),
            ["levels/r2.json"] = Level(Placed("sleeper", 54, 6), Placed("sleeper", 55, 14), Placed("sleeper", 63, 7), Placed("sleeper", 64, 13), Placed("watchman", 67, 10)),
            ["levels/r3.json"] = Level(
                """{ "id": "hall", "volume": { "shape": { "kind": "box", "size": [16, 4, 18], "facing": 0 }, "offset": [0, 2, 0] }, "at": [84, 0, 10] }""",
                Pack("hall", "alpha", 86, 10), Pack("hall", "wolf", 84, 7), Pack("hall", "wolf", 84, 13), Pack("hall", "wolf", 88, 12), Pack("hall", "wolf", 88, 8)),
        };
        for (int region = 0; region < RegionCount; region++)
        {
            files[$"pieces/r{region}.json"] = Piece(region);
        }
        GameSetup setup = new(files);
        RuleSchemaBuilder rules = setup.Rules;
        FlagKind isOfParty = rules.States.AddFlag("party");
        Life life = rules.AddLife(new StandardLife());
        setup.AddHarmBonuses(life);
        rules.AddMovement(SceneParts.Movement);
        rules.AddVolumes(new VolumeOptions());
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        Operation<FaceFormation, FormationFaced> face = rules.AddFormations(new FormationOptions());
        setup.AddStances();
        setup.AddClocks();
        EntityDefinitions definitions = setup.AddEntities(new EntityOptions
        {
            GetStates = made => made.Body is null ? [] : made.Id.Value is "hero" or "companion" ? [life.WithFull(), isOfParty.AsValue()] : [life.WithFull()],
        });
        bool Hostile(WorldView world, EntityId one, EntityId other) => world.Exists(one) && world.Exists(other) && world.Has(one, isOfParty) != world.Has(other, isOfParty);
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = definitions,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = (world, one, other) => world.Has(other, life) && Hostile(world, one, other) },
        });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions
        {
            Life = life,
            CanNotice = (world, one, other) => world.Has(other, life) && Hostile(world, one, other),
            Alarms = (world, one, other) => world.Has(other, life) && !Hostile(world, one, other),
        });
        setup.AddBelonging(definitions);
        setup.AddFindingPacks(definitions, Hostile);
        setup.AddFacingEnemies(awareness, face, Hostile);
        Brains brains = setup.AddBrain(new BrainOptions { Life = life, Awareness = awareness, Orders = orders, IsHostile = Hostile, Abilities = abilities });
        setup.AddSpawners(new SpawnerOptions { Entities = definitions, Life = life });
        RegionMap map = setup.AddPieces();
        Levels levels = setup.AddLevels(definitions, pieces: map);
        LevelTriggers triggers = setup.AddTriggers(new TriggerOptions
        {
            Levels = levels,
            Kinds = new Dictionary<string, Func<WorldView, EntityId, bool>> { ["foe"] = (world, who) => world.Has(who, life) && !world.IsDead(who) && !world.Has(who, isOfParty) },
        });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the lair has problems: " + string.Join(" ", problems));
        }
        Lair lair = new(schema, new Game(life, brains, definitions, map, levels, isOfParty), seed);
        lair.PutParty();
        triggers.Begin(lair.World);
        lair.World.Land();
        lair.UpdateRegions();
        return lair;
    }

    public void Dispose()
    {
        _regions.Dispose();
        _indexes.Dispose();
    }

    public void Replenish()
    {
        World.Land();
        World.Events.Deliver();
        UpdateRegions();
        if (++_steps % OrdersEverySteps != 0)
        {
            return;
        }
        foreach (EntityId who in _party)
        {
            if (World.View.IsDead(who))
            {
                World.Request(_game.Life.Revive, new Revive(who, 100));
            }
            else
            {
                World.Request(_game.Life.Heal, new Heal(who, 10));
            }
        }
        EntityId hero = _party[0];
        float x = World.View.GetPlace(hero).Position.X;
        _goesBack = _goesBack ? x > 4 : x > (RegionCount * Width) - 4;
        if (_game.Brains.FindTarget(World.View, hero) == default)
        {
            World.Attach(hero, new Walk(new NavigationPlace(new Vector3(_goesBack ? 3 : (RegionCount * Width) - 3, 0, Depth / 2)), speed: 4) { AllowsPartialPath = true });
        }
    }

    /// <summary>Saves the world and goes on in the one that is loaded.</summary>
    public void SaveAndLoad()
    {
        World.StepPaused();
        World.Events.Deliver();
        StateSnapshot snapshot = World.CreateSnapshot();
        World.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        DotRecastNavigator navigator = new(MeshSettings);
        foreach (string region in _navigator.Pieces)
        {
            navigator.Add(_ground[region]);
        }
        Dispose();
        (_indexes, _navigator) = (new BepuSpatialIndexProvider(), navigator);
        World = World.Load(_schema, json.ToArray(), navigator: navigator, physics: new(SpatialIndexes: _indexes));
        _regions = OpenRegions();
        foreach (string region in _regions.RegionsToBring.ToList())
        {
            _regions.MarkLoaded(region);
        }
    }

    private WorldRegions OpenRegions() => new(World, _game.Map, _game.Levels, Updates.Watch(new RegionOptions
    {
        Awake = ReachShape.Round(Reach),
        KeptAwake = ReachShape.Round(Reach + 2),
        Regions = new(ReachShape.Round(Reach + 6), ReachShape.Round(Reach + 8), KeptSeconds: 2, RecheckDistance: 0.5f),
        Away = (view, who) => view.Has(who, _game.IsOfParty) ? DepartureDelay.Never : new DepartureDelay(2),
        Died = (view, who) => view.Has(who, _game.IsOfParty) ? DepartureDelay.Never : new DepartureDelay(3),
        TargetOf = _game.Brains.FindTarget,
    }));

    private void PutParty()
    {
        EntityId group = World.Create(new NewEntity { IsGroup = true });
        for (int count = 0; count < PartyIds.Length; count++)
        {
            EntityId who = World.Create(_game.Definitions.Make(new DefinitionId(PartyIds[count]), new NavigationPlace(new Vector3(2, 0, 7 + (count * 2)))));
            World.Attach(who, new Member(group));
            _party.Add(who);
        }
        World.Land();
        foreach (EntityId who in _party)
        {
            _regions.AddSource(who);
        }
    }

    // As a host does between steps, which brings each region at once.
    private void UpdateRegions()
    {
        Updates.Run(_regions);
        _regions.FillWantedRegions(_wanted);
        foreach (string region in _wanted)
        {
            if (!_navigator.Pieces.Contains(region))
            {
                Bring(region);
            }
        }
        while (_regions.TryLetGo(static _ => false, out string gone))
        {
            LetGo(gone);
        }
    }

    // Apart, since a closure is made where its variables begin, also in a step that has no use for it.
    private void Bring(string region)
    {
        World.ChangeGround(() => _navigator.Add(_ground[region]));
        _regions.MarkLoaded(region);
    }

    private void LetGo(string region) => World.ChangeGround(() => _navigator.Remove(region));

    private static string Piece(int region)
    {
        float from = region * Width;
        string links = region + 1 < RegionCount ? $$""", "links": [{ "to": "p{{region + 1}}", "at": [{{from + Width}}, 0, {{Depth / 2}}] }]""" : "";
        return $$"""[{ "id": "p{{region}}", "min": [{{from}}, -1, 0], "max": [{{from + Width}}, 6, {{Depth}}]{{links}} }]""";
    }

    private static string Level(params string[] things) => $"[{string.Join(',', things)}]";

    private static string Placed(string what, float x, float z, string rules = "") => $$"""{ "id": "{{what}}_{{x}}_{{z}}", "what": "{{what}}", "at": [{{x}}, 0, {{z}}], "respawns": true{{rules}} }""";

    private static string Pack(string name, string what, float x, float z) =>
        Placed(what, x, z, $$""", "rules": { "belongs": { "rule": "groups:belongs", "to": "{{name}}_pack", "what": "pack" } }""");
}
