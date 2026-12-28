// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.AI.Moods;
using Ore.AI.Threats;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>Fights of casters and archers around a wall and below a roof, with every way in which a shot can leave, fly and be turned away.
/// <see cref="Outcomes"/> counts how often each came about.</summary>
public sealed class Spells : IScene
{
    private const int InARow = 2;
    private const float Spacing = 40;
    private const float RoofHeight = 5;

    private const string Skills = """
        [
          { "id": "blow", "targets": "enemy", "range": { "most": 1.5 }, "takesPlace": true, "windUp": 0.3, "recovery": 0.5,
            "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 6, "most": 10 }] } }] },
          { "id": "arrow", "targets": "enemy", "range": { "most": 16 }, "needsSight": true, "seenFrom": "eyes", "windUp": 0.4, "recovery": 0.4,
            "do": [{ "shoot": { "what": "arrow", "leads": true, "attachmentPoint": "string" } }],
            "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 8, "most": 12 }] } }] },
          { "id": "wild", "targets": "enemy", "range": { "most": 16 }, "needsSight": true, "windUp": 0.4, "recovery": 0.4, "cooldown": { "seconds": 3 },
            "do": [{ "shoot": { "what": "ricochet", "count": 3, "strays": { "sideways": 8 } } }],
            "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 4, "most": 8 }] } }] },
          { "id": "glance", "on": "strikes", "hits": { "reach": "both", "ends": ["hit"], "onlyIfSurvived": false }, "targets": "enemy", "range": { "most": 20 }, "chance": 0.5,
            "do": [{ "shoot": { "what": "splinter", "from": "target", "to": "nearest", "targets": "enemy", "within": 8 } }],
            "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 3, "most": 5 }] } }] },
          { "id": "meteor", "targets": "enemy", "range": { "most": 14 }, "needsSight": true, "windUp": 0.8, "recovery": 0.4, "cooldown": { "seconds": 3 },
            "do": [{ "shoot": { "what": "rock", "from": "above", "height": 10, "slant": 20, "leads": true } }],
            "onHit": [{ "area": { "sphere": 2.5, "counts": "enemy", "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 10, "most": 16 }] } }] } }],
            "leaves": { "create": "smoke", "until": [], "after": 1, "seconds": 2 } },
          { "id": "curse", "targets": "enemy", "range": { "most": 14 }, "needsSight": true, "windUp": 0.4, "recovery": 0.4, "cooldown": { "seconds": 4 },
            "do": [{ "delayed": { "after": 1.5, "every": 0.5, "times": 3, "until": "user", "do": [{ "strike": { "harm": [{ "kind": "shadow", "least": 3, "most": 5 }] } }] } }] },
          { "id": "lance", "targets": "enemy", "range": { "most": 9 }, "windUp": 0.4, "recovery": 0.4, "cooldown": { "seconds": 2 },
            "do": [{ "area": { "around": "user", "length": 12, "width": 2, "counts": "enemy", "needsSight": true, "speed": 30,
                               "do": [{ "strike": { "harm": [{ "kind": "light", "least": 6, "most": 10 }] } }] } }] },
          { "id": "swarm", "targets": "enemy", "range": { "most": 14 }, "needsSight": true, "windUp": 0.4, "recovery": 0.4,
            "do": [{ "shoot": { "what": "bolt", "count": 5, "every": 0.1, "to": "among", "within": 8, "most": 4, "attachmentPoint": "tip" } }],
            "onHit": [{ "strike": { "harm": [{ "kind": "light", "least": 2, "most": 5 }] } }] }
        ]
        """;

    private const string Entities = """
        [
          { "id": "arrow", "projectile": { "speed": 18, "seconds": 2, "radius": 0.05, "gravity": 9.81 } },
          { "id": "ricochet", "projectile": { "speed": 14, "seconds": 2, "radius": 0.05, "gravity": 9.81, "bounces": { "most": 3, "elasticity": 0.7, "friction": 0.1 } } },
          { "id": "splinter", "projectile": { "speed": 15, "seconds": 1, "radius": 0.05 } },
          { "id": "bolt", "projectile": { "speed": 12, "seconds": 2, "radius": 0.1 } },
          { "id": "rock", "projectile": { "speed": 18, "seconds": 2, "radius": 0.4 } },
          { "id": "staff", "isItem": true, "takes": { "hand": 1 }, "attachmentPoints": { "tip": { "ahead": 0.3, "up": 0.7 } } },
          { "id": "bow", "isItem": true, "takes": { "hand": 1 }, "attachmentPoints": { "string": { "ahead": 0.4, "up": -0.2 } } },
          { "id": "wall", "volume": { "shape": { "kind": "box", "size": [6, 2.5, 0.6], "facing": 0 } }, "rules": { "blocks": { "rule": "things:blocks" } } },
          { "id": "fence", "volume": { "shape": { "kind": "box", "size": [6, 1.4, 0.4], "facing": 0 } }, "rules": { "blocks": { "rule": "things:blocks" } } },
          { "id": "smoke", "volume": { "shape": { "kind": "box", "size": [3, 2.5, 3], "facing": 0 } }, "rules": { "blocks": { "rule": "things:blocks", "ground": false, "shots": false } } },
          { "id": "roof", "volume": { "shape": { "kind": "box", "size": [12, 0.4, 16], "facing": 0 } }, "rules": { "blocks": { "rule": "things:blocks", "ground": false } } },
          { "id": "fighter", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "attachmentPoints": { "hand": { "ahead": 0.3, "right": 0.3, "up": 1.2 } }, "rules": {
            "sight": { "rule": "ai:sight", "range": 20, "nearMiss": 1.5 },
            "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities" }] } } },
          { "id": "warden", "inherits": "fighter", "rules": {
            "known": { "rule": "abilities:known", "abilities": ["blow"] },
            "sight": { "range": 8 },
            "anger": { "rule": "ai:mood", "mood": "anger" },
            "shield": { "rule": "abilities:deflects", "to": ["shooter", "ground"], "chance": 0.4, "angle": 180 } } },
          { "id": "monk", "inherits": "warden", "rules": { "shield": { "to": ["nearest", "bounce"], "strays": { "sideways": 10 } } } },
          { "id": "archer", "inherits": "fighter", "holds": [{ "item": "bow", "slots": ["hand"] }], "rules": { "known": { "rule": "abilities:known", "abilities": ["arrow", "wild", "glance"] } } },
          { "id": "mage", "inherits": "fighter", "holds": [{ "item": "staff", "slots": ["hand"] }], "rules": { "known": { "rule": "abilities:known", "abilities": ["meteor", "curse", "lance", "swarm"] } } }
        ]
        """;

    private static readonly string[] Roles = ["warden", "monk", "archer", "mage", "mage"];
    private static readonly Vector3 WallSize = new(6, 2.5f, 0.6f);
    private static readonly Vector3 WallAt = new(4, 1.25f, 0);
    private static readonly Vector3 FenceSize = new(6, 1.4f, 0.4f);
    private static readonly Vector3 FenceAt = new(3, 0.7f, 6.8f);
    private static readonly Vector3 RoofAt = new(-6, RoofHeight, 0);

    private readonly RuleSchema _schema;
    private readonly EntityDefinitions _definitions;
    private readonly NavigationMesh _mesh;
    private readonly BepuSolidGround _ground;
    private readonly StateValue _red;
    private readonly Random _random;
    private readonly List<EntityId> _people = [];
    private readonly List<EntityId> _groups = [];
    private readonly HashSet<EntityId> _fallen = [];
    private readonly HashSet<EntityId> _arrows = [];
    private readonly Dictionary<EntityId, HashSet<EntityId>> _sharing = [];
    private readonly HashSet<(EntityId Source, EntityId Target)> _attacked = [];
    private readonly HashSet<(EntityId Source, EntityId Target)> _pierced = [];
    private readonly List<(EntityId Observer, EntityId Other)> _noticed = [];
    private readonly Dictionary<string, int> _outcomes = new()
    {
        ["left an attachment point"] = 0,
        ["led a walker"] = 0,
        ["came from above"] = 0,
        ["began below a roof"] = 0,
        ["struck several in a lane"] = 0,
        ["shared among several"] = 0,
        ["went on from the target"] = 0,
        ["turned away"] = 0,
        ["noticed by a near miss"] = 0,
        ["angry"] = 0,
        ["bounced"] = 0,
        ["struck low cover"] = 0,
        ["struck later"] = 0,
    };

    private BepuSpatialIndexProvider _indexes;

    private Spells(RuleSchema schema, EntityDefinitions definitions, NavigationMesh mesh, BepuSolidGround ground, StateValue red, int seed)
    {
        (_schema, _definitions, _mesh, _ground, _red, _random) = (schema, definitions, mesh, ground, red, new Random(seed));
        _indexes = new BepuSpatialIndexProvider();
        World = new World(schema, SceneParts.TicksPerSecond, (ulong)seed, navigator: new DotRecastNavigator(mesh), physics: new(new SolidObstacles(ground), _indexes));
        Listen();
    }

    public World World { get; private set; }

    /// <summary>How often each came about that the scene is made for. One that stays 0 is a fault.</summary>
    public IReadOnlyDictionary<string, int> Outcomes => _outcomes;

    /// <param name="people">How many people there are, ten to a fight.</param>
    /// <param name="seed">The seed of what happens.</param>
    public static Spells Create(int people, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = Skills,
            ["entities/all.json"] = Entities,
            ["moods/all.json"] = """
                [{ "id": "anger", "raisedBy": [{ "on": "threat", "to": "threat" }], "stages": [{ "at": 20, "status": "angry", "do": [{ "command": "change_threat", "who": "user", "of": "source", "factor": 0 }] }] }]
                """,
            ["statuses/all.json"] = SceneParts.Statuses,
            ["equipment/all.json"] = """[{ "id": "human", "slots": { "hand": "hand" } }]""",
        });
        RuleSchemaBuilder rules = setup.Rules;
        FlagKind red = rules.States.AddFlag("red");
        Life life = rules.AddLife(new StandardLife());
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddItems(new ItemOptions());
        rules.AddMovement(SceneParts.Movement);
        rules.AddVolumes(new VolumeOptions());
        setup.AddMechanisms();
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        setup.AddClocks();
        EntityDefinitions definitions = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [life.WithFull()] });
        setup.AddEquipment(definitions);
        bool Hostile(WorldView world, EntityId one, EntityId other) => world.Exists(one) && world.Exists(other) && world.Has(one, red) != world.Has(other, red);
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = definitions,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>>
            {
                ["enemy"] = (world, one, other) => world.Has(other, life) && Hostile(world, one, other),
            },
        });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions
        {
            Life = life,
            CanNotice = (world, one, other) => world.Has(other, life) && Hostile(world, one, other),
        });
        setup.AddThreat(awareness);
        Brains brains = setup.AddBrain(new BrainOptions
        {
            Life = life,
            Awareness = awareness,
            Orders = orders,
            IsHostile = Hostile,
            Abilities = abilities,
            IgnoreSeconds = 2,
        });
        setup.AddMoods(brains, setup.AddStatuses());
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the spells has problems: " + string.Join(" ", problems));
        }
        int fights = Math.Max(1, people / (Roles.Length * 2));
        NavigationGeometry geometry = CreateGeometry(fights);
        BepuSolidGround ground = new();
        ground.Add(1, [.. geometry.Vertices], [.. geometry.Triangles], default, Quaternion.Identity);
        Spells spells = new(schema, definitions, NavigationMesh.Build(geometry, new NavigationMeshSettings()), ground, red.AsValue(), seed);
        for (int fight = 0; fight < fights; fight++)
        {
            spells.World.Create(definitions.Make(new DefinitionId("wall"), new NavigationPlace(MiddleOf(fight) + WallAt)));
            spells.World.Create(definitions.Make(new DefinitionId("fence"), new NavigationPlace(MiddleOf(fight) + FenceAt)));
            spells.World.Create(definitions.Make(new DefinitionId("roof"), new NavigationPlace(MiddleOf(fight) + RoofAt)));
            spells._groups.Add(spells.World.Create(new NewEntity { IsGroup = true }));
            spells._groups.Add(spells.World.Create(new NewEntity { IsGroup = true }));
        }
        for (int place = 0; place < fights * Roles.Length * 2; place++)
        {
            spells._people.Add(default);
            spells.Fill(place);
        }
        spells.World.Land();
        return spells;
    }

    public void Dispose()
    {
        _indexes.Dispose();
        _ground.Dispose();
    }

    /// <summary>Counts what the last step brought about, and puts somebody new in the place of each who fell.</summary>
    public void Replenish()
    {
        CountShots();
        World.Events.Deliver();
        foreach ((EntityId observer, EntityId other) in _noticed)
        {
            if (!_attacked.Contains((other, observer)))
            {
                _outcomes["noticed by a near miss"]++;
            }
        }
        _noticed.Clear();
        _attacked.Clear();
        _pierced.Clear();
        for (int place = 0; place < _people.Count && _fallen.Count > 0; place++)
        {
            if (_fallen.Remove(_people[place]))
            {
                World.Remove(_people[place]);
                Fill(place);
            }
        }
        World.Land();
    }

    /// <summary>Goes on in a world that was loaded from a save of this one.</summary>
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
        _indexes.Dispose();
        _indexes = new BepuSpatialIndexProvider();
        World = World.Load(_schema, json.ToArray(), navigator: new DotRecastNavigator(_mesh), physics: new(new SolidObstacles(_ground), _indexes));
        Listen();
    }

    private void Listen()
    {
        World.Events.Listen<Died>(died => _fallen.Add(died.Event.Who));
        World.Events.Listen<AbilityStarted>(told => _sharing[told.Event.User] = []);
        World.Events.Listen<Attacked>(told => Count(told.Event));
        World.Events.Listen<ProjectileDeflected>(_ => _outcomes["turned away"]++);
        World.Events.Listen<ProjectileBounced>(_ => _outcomes["bounced"]++);
        World.Events.Listen<ThreatFell>(_ => _outcomes["angry"]++);
        World.Events.Listen<Noticed>(told =>
        {
            if (told.Event.How == NoticedBy.Shot)
            {
                _noticed.Add((told.Event.Observer, told.Event.Other));
            }
        });
    }

    private void Count(in Attacked happened)
    {
        (EntityId source, EntityId target) = (happened.Outcome.Context.Source, happened.Outcome.Context.Target);
        _attacked.Add((source, target));
        if (happened.Outcome.Context.Ability.Value == "curse")
        {
            _outcomes["struck later"]++;
        }
        if (happened.Outcome.Context.Ability.Value == "lance" && _pierced.Add((source, target)) && _pierced.Count(one => one.Source == source) == 2)
        {
            _outcomes["struck several in a lane"]++;
        }
    }

    private void CountShots()
    {
        WorldView view = World.View;
        foreach (ProjectileChange change in World.ProjectileChanges)
        {
            if (change.Causes.HasFlag(ProjectileChangeCauses.New) && Abilities.TryGetOrigin(view, change.Projectile, out AbilityOrigin origin)
                && view.TryGetPlace(origin.User, out NavigationPlace user))
            {
                CountShot(view, change, origin, user.Position);
            }
            if (change.Causes.HasFlag(ProjectileChangeCauses.Gone) && _arrows.Remove(change.Projectile) && change.Body == default && IsAtFence(change.Position))
            {
                _outcomes["struck low cover"]++;
            }
        }
    }

    private void CountShot(WorldView view, in ProjectileChange shot, AbilityOrigin origin, Vector3 user)
    {
        float fromUser = Level(shot.PositionBefore - user).Length();
        EntityId target = view.GetProjectile(shot.Projectile).Target;
        switch (origin.Ability.Value)
        {
            case "meteor" when shot.PositionBefore.Y > RoofHeight:
                _outcomes["came from above"]++;
                break;
            case "meteor" when shot.PositionBefore.Y > RoofHeight / 2:
                _outcomes["began below a roof"]++;
                break;
            case "glance" when fromUser > 2:
                _outcomes["went on from the target"]++;
                break;
            case "swarm" when target != default && _sharing.GetValueOrDefault(origin.User) is { } sharing && sharing.Add(target) && sharing.Count == 3:
                _outcomes["shared among several"]++;
                break;
            case "arrow":
                _arrows.Add(shot.Projectile);
                _outcomes["left an attachment point"] += fromUser > 0.3f ? 1 : 0;
                _outcomes["led a walker"] += view.TryGetPlace(target, out NavigationPlace at) && IsAimedBeside(shot, at.Position) ? 1 : 0;
                break;
        }
    }

    // More than the target walks within the step in which the shot leaves.
    private static bool IsAimedBeside(in ProjectileChange shot, Vector3 target)
    {
        Vector2 way = Level(target - shot.PositionBefore), flies = Vector2.Normalize(Level(shot.Velocity));
        return MathF.Abs((way.X * flies.Y) - (way.Y * flies.X)) > 0.4f;
    }

    private void Fill(int place)
    {
        (int fight, int role) = (place / (Roles.Length * 2), place % Roles.Length);
        bool isRed = place / Roles.Length % 2 == 0;
        float back = role < 2 ? 5 : 8;
        Vector3 at = MiddleOf(fight) + new Vector3((role * 4) - 8 + _random.NextSingle(), 0, (isRed ? back : -back) + _random.NextSingle());
        NewEntity made = _definitions.Make(new DefinitionId(Roles[role]), new NavigationPlace(at));
        EntityId who = World.Create(isRed ? made with { States = [.. made.States, _red] } : made);
        World.Attach(who, new Member(_groups[(fight * 2) + (isRed ? 0 : 1)]));
        _people[place] = who;
    }

    private bool IsAtFence(Vector3 point) => Enumerable.Range(0, _groups.Count / 2).Any(fight =>
    {
        Vector3 away = Vector3.Abs(point - MiddleOf(fight) - FenceAt);
        return away.X < (FenceSize.X / 2) + 0.1f && away.Y < (FenceSize.Y / 2) + 0.1f && away.Z < (FenceSize.Z / 2) + 0.1f;
    });

    private static Vector2 Level(Vector3 way) => new(way.X, way.Z);

    private static Vector3 MiddleOf(int fight) => new(((fight % InARow) - 0.5f) * Spacing, 0, ((fight / InARow) - 0.5f) * Spacing);

    private static NavigationGeometry CreateGeometry(int fights)
    {
        const float Half = SceneParts.FloorHalfSizeMeters;
        return new NavigationGeometry
        {
            Vertices = [new(-Half, 0, -Half), new(-Half, 0, Half), new(Half, 0, Half), new(Half, 0, -Half)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1, 1],
            PreparedObstacles = Enumerable.Range(0, fights)
                .SelectMany(static fight => new[] { new NavigationObstacle(MiddleOf(fight) + WallAt, WallSize, 0), new NavigationObstacle(MiddleOf(fight) + FenceAt, FenceSize, 0) })
                .Index().ToDictionary(static one => (ulong)one.Index + 1, static one => one.Item),
        };
    }
}
