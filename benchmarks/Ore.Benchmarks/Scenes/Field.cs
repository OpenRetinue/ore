// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.AI.Targets;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Bepu;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>A party of four with items, attributes, amounts and a formation, on its way through a long country of packs of wolves, of which those near
/// the party are awake. Wolves slow whom they bite, mud slows whoever is in it, and a blessing of the party strengthens its members.
/// <see cref="Replenish"/> puts a new wolf in the place of each that fell, once the party is far from there.</summary>
public sealed class Field : IRegionScene
{
    private const int Heroes = 4;
    private const int WolvesInAPack = 6;
    private const int RegionCount = 10;
    private const float Width = 60;
    private const float Depth = 40;
    private const float AwakeMeters = 40;
    private const float LegMeters = 20;
    private const int LegSteps = 300;

    private const string Attributes = """
        [
          { "id": "level", "is": 5 },
          { "id": "strength", "is": 10, "least": 1 },
          { "id": "spirit", "is": "8 + base(level)" },
          { "id": "full_life", "is": "20 + strength * 3" },
          { "id": "pace", "is": 1, "least": 0.2 }
        ]
        """;

    private const string Amounts = """
        [
          { "id": "mana", "most": "20 + spirit * 2", "regains": "1 + spirit * 0.1" },
          { "id": "stamina", "most": "40 + strength", "regains": 6, "pause": 1 }
        ]
        """;

    private const string Abilities = """
        [
          { "id": "bite", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.4, "recovery": 0.5, "repeats": true,
            "do": [{ "strike": { "harm": [{ "kind": "steel", "least": "2 + user.strength * 0.1", "most": "4 + user.strength * 0.2" }] } }],
            "leaves": { "attach": { "rule": "attributes:change", "of": "pace", "factor": 0.9 }, "to": "target", "until": [], "seconds": 2 } },
          { "id": "slash", "targets": "enemy", "range": { "most": 1.5 }, "takesPlace": true, "windUp": 0.4, "recovery": 0.4, "costs": { "stamina": 5 },
            "do": [{ "strike": { "harm": [{ "kind": "steel", "least": "4 + user.strength * 0.3", "most": "8 + user.strength * 0.5" }] } }] },
          { "id": "fire", "targets": "enemy", "range": { "most": 12 }, "windUp": 0.6, "recovery": 0.3, "cooldown": { "seconds": 3 }, "costs": { "mana": 10 }, "ai": { "weight": 2 },
            "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "strike": { "harm": [{ "kind": "fire", "least": "4 + user.spirit * 0.4", "most": "8 + user.spirit * 0.8" }] } }] }
        ]
        """;

    private const string Equipment = """
        [{ "id": "human", "slots": { "main_hand": "hand", "off_hand": "hand", "head": "head", "chest": "chest", "ring_left": "finger", "ring_right": "finger" } }]
        """;

    private const string Entities = """
        [
          { "id": "wolf", "body": { "radius": 0.4, "height": 1 }, "marks": ["beast"], "attributes": { "strength": 8, "level": 3 },
            "rules": {
              "sight": { "rule": "ai:sight", "range": 15, "near": 4 },
              "known": { "rule": "abilities:known", "abilities": ["bite"] },
              "brain": { "rule": "ai:brain", "reactionSeconds": 0.2, "reactionSpreadSeconds": 0.2, "choices": [{ "choice": "ai:abilities" }, { "choice": "ai:keep-near", "distance": 4, "speed": 2 }] } } },
          { "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "marks": ["party"], "equipment": "human", "amounts": ["mana", "stamina"],
            "attributes": { "strength": 16, "level": 9, "full_life": 100000 },
            "holds": [{ "item": "sword", "worn": true }, { "item": "helmet", "worn": true }, { "item": "mail", "worn": true }, { "item": "ring", "worn": true },
                      { "item": "ring", "worn": true }, { "item": "bread" }, { "item": "bread" }, { "item": "bread" }, { "item": "bread" }],
            "rules": {
              "sight": { "rule": "ai:sight", "range": 15, "near": 4 },
              "known": { "rule": "abilities:known", "abilities": ["slash", "fire"] } } },
          { "id": "follower", "inherits": "hero", "rules": {
              "brain": { "rule": "ai:brain", "reactionSeconds": 0.2, "reactionSpreadSeconds": 0.2, "choices": [
                { "choice": "ai:keep-near", "distance": 15, "speed": 5 }, { "choice": "ai:abilities" }, { "choice": "ai:keep-near", "distance": 2, "speed": 4 }] } } },
          { "id": "company", "isGroup": true, "rules": {
              "places": { "rule": "ore:formation", "places": [{ "right": 1, "behind": 2 }, { "right": -1, "behind": 2 }, { "right": 0, "behind": 4 }] },
              "blessing": { "rule": "attributes:change", "of": "strength", "add": 3 } } },
          { "id": "sword", "isItem": true, "takes": { "hand": 1 }, "rules": { "strong": { "rule": "attributes:change", "of": "strength", "add": 4 } } },
          { "id": "helmet", "isItem": true, "takes": { "head": 1 }, "rules": { "wise": { "rule": "attributes:change", "of": "spirit", "add": 2 } } },
          { "id": "mail", "isItem": true, "takes": { "chest": 1 }, "rules": { "strong": { "rule": "attributes:change", "of": "strength", "share": 0.1 }, "slow": { "rule": "attributes:change", "of": "pace", "share": -0.1 } } },
          { "id": "ring", "isItem": true, "takes": { "finger": 1 }, "rules": { "wise": { "rule": "attributes:change", "of": "spirit", "share": 0.05 } } },
          { "id": "bread", "isItem": true },
          { "id": "ball", "projectile": { "speed": 15, "seconds": 2, "radius": 0.2 } },
          { "id": "mud", "volume": { "shape": { "kind": "box", "size": [10, 2, 10], "facing": 0 } }, "rules": { "slow": { "rule": "attributes:change", "of": "pace", "factor": 0.6 } } }
        ]
        """;

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly WorldRegions _regions;
    private readonly EntityDefinitions _entities;
    private readonly List<EntityId> _party = [];
    private readonly List<string> _wanted = [];
    private readonly Dictionary<EntityId, (Vector3 Home, EntityId Pack)> _wolves = [];
    private readonly List<EntityId> _fallen = [];
    private readonly List<(Vector3 Home, EntityId Pack)> _empty = [];
    private int _turn;
    private float _heading = 1;

    private Field(World world, BepuSpatialIndexProvider indexes, WorldRegions regions, RegionUpdates updates, EntityDefinitions entities)
    {
        World = world;
        _indexes = indexes;
        _regions = regions;
        Updates = updates;
        _entities = entities;
    }

    public World World { get; }

    public RegionUpdates Updates { get; }

    /// <summary>The party, its leader first.</summary>
    public IReadOnlyList<EntityId> Party => _party;

    /// <summary>All wolves that live.</summary>
    public IReadOnlyCollection<EntityId> Wolves => _wolves.Keys;

    /// <summary>How many wolves have fallen and been replaced.</summary>
    public int Replaced { get; private set; }

    /// <param name="people">How many there are, four of whom are the party.</param>
    /// <param name="seed">The seed of where the packs live and of what happens.</param>
    /// <param name="everybodyLasts">Whether a save keeps everybody, and not only those with a name.</param>
    public static Field Create(int people, int seed = 1, bool everybodyLasts = false)
    {
        MemoryContentFiles files = new()
        {
            ["attributes/all.json"] = Attributes,
            ["amounts/all.json"] = Amounts,
            ["abilities/all.json"] = Abilities,
            ["equipment/all.json"] = Equipment,
            ["entities/all.json"] = Entities,
        };
        Dictionary<string, NavigationGeometry> geometry = [];
        for (int region = 0; region < RegionCount; region++)
        {
            float from = region * Width;
            string link = region + 1 < RegionCount ? $$""", "links": [{ "to": "r{{region + 1}}", "at": [{{from + Width}}, 0, {{Depth / 2}}] }]""" : "";
            files[$"pieces/r{region}.json"] = $$"""[{ "id": "r{{region}}", "min": [{{from}}, -1, 0], "max": [{{from + Width}}, 6, {{Depth}}]{{link}} }]""";
            files[$"levels/r{region}.json"] = $$"""[{ "id": "mud_{{region}}", "what": "mud", "at": [{{from + (Width / 2)}}, 0, {{Depth / 2}}] }]""";
            geometry[$"r{region}"] = new()
            {
                Vertices = [new(from, 0, 0), new(from, 0, Depth), new(from + Width, 0, Depth), new(from + Width, 0, 0)],
                Triangles = [0, 1, 2, 0, 2, 3],
                TriangleLayers = [1, 1],
            };
        }
        RuleSchema schema = Prepare(files, out RegionMap map, out Levels levels, out EntityDefinitions entities);
        NavigationMeshSettings settings = new();
        DotRecastNavigator navigator = new(settings);
        BepuSpatialIndexProvider indexes = new();
        World world = new(schema, SceneParts.TicksPerSecond, (ulong)seed, navigator: navigator, physics: new(SpatialIndexes: indexes));
        RegionUpdates updates = new();
        WorldRegions regions = new(world, map, levels, updates.Watch(new RegionOptions
        {
            Lasts = (view, who) => everybodyLasts || view.TryGetName(who, out _),
            Awake = ReachShape.Round(AwakeMeters),
            KeptAwake = ReachShape.Round(AwakeMeters + 5),
            Regions = new(ReachShape.Round(AwakeMeters + 25), ReachShape.Round(AwakeMeters + 30), KeptSeconds: 2, RecheckDistance: 1),
        }));
        world.ChangeGround(() =>
        {
            foreach (NavigationMesh mesh in NavigationMesh.BuildRegions(geometry, settings))
            {
                navigator.Add(mesh);
            }
        });
        Field field = new(world, indexes, regions, updates, entities);
        field.AddParty();
        field.AddPacks(people - Heroes, new Random(seed));
        world.Land();
        field.UpdateRegions();
        return field;
    }

    public void Dispose()
    {
        _regions.Dispose();
        _indexes.Dispose();
    }

    public void Replenish()
    {
        World.Events.Deliver();
        foreach (EntityId who in _fallen)
        {
            if (_wolves.Remove(who, out (Vector3 Home, EntityId Pack) wolf))
            {
                World.Remove(who);
                _empty.Add(wolf);
            }
        }
        _fallen.Clear();
        float at = World.View.GetPlace(_party[0]).Position.X;
        for (int index = _empty.Count - 1; index >= 0; index--)
        {
            if (MathF.Abs(_empty[index].Home.X - at) > AwakeMeters / 2)
            {
                AddWolf(_empty[index].Home, _empty[index].Pack);
                _empty.RemoveAt(index);
                Replaced++;
            }
        }
        World.Land();
        UpdateRegions();
        if (_turn++ % LegSteps == 0)
        {
            _heading = at + (_heading * LegMeters) is > 5 and < (RegionCount * Width) - 5 ? _heading : -_heading;
            World.Attach(_party[0], new Walk(new NavigationPlace(new Vector3(at + (_heading * LegMeters), 0, Depth / 2)), speed: 4) { AllowsPartialPath = true });
        }
    }

    private static RuleSchema Prepare(MemoryContentFiles files, out RegionMap map, out Levels levels, out EntityDefinitions entities)
    {
        GameSetup setup = new(files);
        RuleSchemaBuilder rules = setup.Rules;
        Life life = null!;
        GameAmounts amounts = null!;
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddVolumes(new VolumeOptions());
        rules.AddItems(new ItemOptions());
        EntityDefinitions made = entities = setup.AddEntities(new EntityOptions { GetStates = one => one.Body is null ? [] : [life.WithFull()] });
        GameAttributes attributes = setup.AddAttributes();
        rules.AddMovement(SceneParts.Movement with { Speed = attributes.AsValue<MoveSpeed>("pace", static asked => asked.Of, static (asked, pace) => asked.Base * pace) });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        setup.AddClocks();
        rules.AddFormations(new FormationOptions());
        life = rules.AddLife(attributes.AsValue<FullLife>("full_life", static asked => asked.Of));
        amounts = setup.AddAmounts();
        setup.AddEquipment(entities);
        levels = setup.AddLevels(entities, pieces: map = setup.AddPieces());
        bool Hostile(WorldView world, EntityId one, EntityId other) =>
            world.Exists(one) && world.Exists(other) && made.HasMark(world, one, new("party")) != made.HasMark(world, other, new("party"));
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = (world, one, other) => world.Has(other, life) && Hostile(world, one, other) },
        });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions
        {
            Life = life,
            CanNotice = (world, one, other) => world.Has(other, life) && Hostile(world, one, other),
            Alarms = (world, one, other) => !Hostile(world, one, other),
        });
        setup.AddBrain(new BrainOptions
        {
            Life = life,
            Awareness = awareness,
            Orders = orders,
            IsHostile = Hostile,
            MakeAttack = static (_, _, _) => null,
            Abilities = abilities,
            GetLeash = static (_, _) => 20,
            IgnoreSeconds = 2,
        });
        return setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) && schema is not null ? schema
            : throw new InvalidOperationException("The content of the field has problems: " + string.Join(" ", problems));
    }

    private void AddParty()
    {
        EntityId group = World.Create(_entities.Make(new DefinitionId("company")));
        World.Attach(group, new SharedAwareness(1) { Range = 20 });
        for (int index = 0; index < Heroes; index++)
        {
            EntityId hero = World.Create(_entities.Make(new DefinitionId(index == 0 ? "hero" : "follower"), new(new Vector3(8 + (index * 1.5f), 0, Depth / 2))));
            World.Attach(hero, new Member(group));
            _party.Add(hero);
        }
        World.SetLeader(new SetLeader(group, _party[0]));
        _regions.AddSource(_party[0]);
        World.Events.Listen<Died>(died => _fallen.Add(died.Event.Who));
    }

    private void AddPacks(int wolves, Random random)
    {
        EntityId pack = default;
        Vector3 den = default;
        for (int count = 0; count < wolves; count++)
        {
            if (count % WolvesInAPack == 0)
            {
                pack = World.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(1) { Range = 15 }] });
                den = new(20 + (random.NextSingle() * ((RegionCount * Width) - 25)), 0, 5 + (random.NextSingle() * (Depth - 10)));
            }
            AddWolf(den + new Vector3((random.NextSingle() - 0.5f) * 8, 0, (random.NextSingle() - 0.5f) * 8), pack);
        }
    }

    private void AddWolf(Vector3 home, EntityId pack)
    {
        NavigationPlace place = new(home);
        EntityId wolf = World.Create(_entities.Make(new DefinitionId("wolf"), place));
        World.Attach(wolf, new Home(place));
        World.Attach(wolf, new Member(pack));
        _wolves.Add(wolf, (home, pack));
    }

    private void UpdateRegions()
    {
        Updates.Run(_regions);
        _regions.FillWantedRegions(_wanted);
        foreach (string region in _wanted)
        {
            _regions.MarkLoaded(region);
        }
    }
}
