// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Benchmarks.Scenes;

/// <summary>Two sides that fight on an open floor with melee blows, bolts, area attacks, charges that stun and healing, until the
/// measured steps are over: <see cref="Replenish"/> puts a new fighter in the place of each that fell.</summary>
public sealed class Battle : IScene
{
    private const int TicksPerSecond = 20;
    private const float SideDistanceMeters = 10;
    private const float SideWidthMeters = 20;
    private const float SideDepthMeters = 40;
    private const float FloorHalfSizeMeters = 50;

    private const string Strike = """{ "strike": { "harm": [{ "kind": "steel", "least": 6, "most": 14 }] } }""";

    private static readonly string[] Extras = ["bolt", "blast", "whirl", "charge", "heal"];

    private const string Abilities = $$"""
        [
          { "id": "blow", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.4, "recovery": 0.4, "repeats": true, "do": [{{Strike}}] },
          { "id": "bolt", "targets": "enemy", "range": { "most": 10 }, "windUp": 0.5, "recovery": 0.3, "cooldown": { "seconds": 3 }, "do": [{ "shoot": { "what": "ball" } }], "onHit": [{{Strike}}], "ai": { "weight": 2 } },
          { "id": "blast", "targets": ["enemy", "point"], "range": { "most": 12 }, "windUp": 0.8, "cooldown": { "seconds": 6 }, "ai": { "reaches": 2, "weight": 3 }, "do": [{ "area": { "sphere": 2.5, "counts": "enemy", "do": [{{Strike}}] } }] },
          { "id": "whirl", "targets": "self", "windUp": 0.3, "recovery": 0.4, "cooldown": { "seconds": 4 }, "ai": { "reaches": 2, "weight": 3 }, "do": [{ "area": { "sphere": 2.5, "counts": "enemy", "do": [{{Strike}}] } }] },
          { "id": "charge", "targets": "enemy", "range": { "least": 3, "most": 10 }, "runsIn": { "speed": 9, "to": 0.8 }, "paysAt": "start", "cooldown": { "seconds": 5 }, "windUp": 0.2, "recovery": 0.4, "do": [{{Strike}}, { "attach": { "rule": "stun", "seconds": 1 }, "to": "target" }] },
          { "id": "heal", "targets": ["self", "friend"], "range": { "most": 8 }, "windUp": 0.5, "cooldown": { "seconds": 3 }, "marks": ["heal"], "ai": { "if": "target.life_share < 0.6", "weight": "2 - target.life_share" }, "do": [{ "attach": { "rule": "mend" }, "to": "target" }] }
        ]
        """;

    private const string Entities = """[{ "id": "ball", "projectile": { "speed": 15, "seconds": 2, "radius": 0.2 } }]""";

    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices = [new(-FloorHalfSizeMeters, 0, -FloorHalfSizeMeters), new(-FloorHalfSizeMeters, 0, FloorHalfSizeMeters), new(FloorHalfSizeMeters, 0, FloorHalfSizeMeters), new(FloorHalfSizeMeters, 0, -FloorHalfSizeMeters)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1, 1],
        },
        new NavigationMeshSettings());

    private readonly Random _random;
    private readonly Life _life;
    private readonly FlagKind _red;
    private readonly KnownAbilitiesOf _knows;
    private readonly EntityId[] _groups = new EntityId[2];
    private readonly List<EntityId> _people = [];
    private readonly Dictionary<EntityId, int> _sides = [];
    private readonly List<EntityId> _fallen = [];

    private readonly BepuSpatialIndexProvider _indexes;

    private Battle(World world, BepuSpatialIndexProvider indexes, Life life, FlagKind red, KnownAbilitiesOf knows, int seed)
    {
        World = world;
        _indexes = indexes;
        _life = life;
        _red = red;
        _knows = knows;
        _random = new Random(seed);
    }

    private delegate KnownAbilities KnownAbilitiesOf(IEnumerable<string> names);

    public World World { get; }

    public void Dispose() => _indexes.Dispose();

    public Life Life => _life;

    /// <summary>Everybody who is in the battle now, living or fallen and not yet replaced.</summary>
    public IReadOnlyList<EntityId> People => _people;

    /// <summary>How many have fallen and been replaced.</summary>
    public int Replaced { get; private set; }

    /// <summary>Makes a battle of two sides of the same size, with everybody within sight of the others.</summary>
    /// <param name="perSide">How many fight on each side.</param>
    /// <param name="seed">What the random numbers start from.</param>
    /// <param name="turns">How work goes in turns, or null as usual.</param>
    public static Battle Create(int perSide, int seed = 1, TurnOptions? turns = null)
    {
        GameSetup setup = new(new MemoryContentFiles { ["abilities/all.json"] = Abilities, ["entities/all.json"] = Entities });
        RuleSchemaBuilder rules = setup.Rules;
        rules.Turns = turns ?? rules.Turns;
        FlagKind red = rules.States.AddFlag("red");
        rules.AddProjectiles(new ProjectileOptions());
        Life life = rules.AddLife(new StandardLife());
        setup.Facts.AddName(new GameName("target.life_share", FormulaType.Number, scope => (float)(scope.World.Get(scope["target"], life) / 100)));
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings { LeastProgressMeters = 0.05f, WaitSeconds = 1, ForceSeconds = 1, StallSeconds = 4, BlockedSeconds = 10, ArrivalMeters = 0.05f, NearGoalMeters = 0.5f, NearGoalSeconds = 1 },
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        setup.AddClocks();
        ConditionKind stunned = rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        rules.AddRule("stun", 1, new StunRule(stunned));
        rules.AddRule("mend", 1, new MendRule(life));
        bool Hostile(WorldView world, EntityId one, EntityId other) => world.Exists(one) && world.Exists(other) && world.Has(one, red) != world.Has(other, red);
        Abilities abilities = null!;
        abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = setup.AddEntities(new EntityOptions { GetStates = _ => [] }),
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>>
            {
                ["enemy"] = (world, one, other) => world.Has(other, life) && Hostile(world, one, other),
                ["friend"] = (world, one, other) => world.Has(other, life) && !Hostile(world, one, other),
            },
        });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions { Life = life, CanNotice = (world, one, other) => world.Has(other, life) && Hostile(world, one, other) });
        setup.AddBrain(new BrainOptions { Life = life, Awareness = awareness, Orders = orders, IsHostile = Hostile, MakeAttack = static (_, _, _) => null, Abilities = abilities });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            throw new InvalidOperationException("The content of the battle has problems: " + string.Join(" ", problems));
        }

        BepuSpatialIndexProvider indexes = new();
        World world = new(schema, TicksPerSecond, (ulong)seed, navigator: new DotRecastNavigator(Floor), physics: new(SpatialIndexes: indexes));
        Battle battle = new(world, indexes, life, red, names => new([.. names.Select(name => new DefinitionReference<AbilityDefinition>(abilities.Find(new(name))!))]), seed);
        world.Events.Listen<Died>(died => battle._fallen.Add(died.Event.Who));
        for (int side = 0; side < 2; side++)
        {
            battle._groups[side] = world.Create(new NewEntity { IsGroup = true });
            for (int count = 0; count < perSide; count++)
            {
                battle.Add(side);
            }
        }
        return battle;
    }

    /// <summary>Delivers what the last step told and puts a new fighter in the place of each who fell, landed at once so that the next
    /// step does not do it. Call it between steps.</summary>
    public void Replenish()
    {
        World.Events.Deliver();
        foreach (EntityId who in _fallen)
        {
            if (!_sides.Remove(who, out int side))
            {
                continue;
            }
            World.Remove(who);
            _people.Remove(who);
            Add(side);
            Replaced++;
        }
        _fallen.Clear();
        World.Land();
    }

    public bool IsRed(EntityId who) => World.View.Has(who, _red);

    private void Add(int side)
    {
        string[] knows = ["blow", .. Extras.Where(_ => _random.Next(3) == 0)];
        UseAbilities fights = new();
        Brain brain = new(knows.Contains("heal") ? [new UseAbilities { Marks = [new("heal")] }, fights] : [fights]) { ReactionSeconds = 0.2f, ReactionSpreadSeconds = 0.2f };
        EntityId who = World.Create(new NewEntity
        {
            States = [_life.WithFull(), .. side == 0 ? new[] { _red.AsValue() } : []],
            Body = new CylinderShape(0.4f, 1.8f),
            Place = new(new Vector3((side == 0 ? -SideDistanceMeters : SideDistanceMeters) + ((_random.NextSingle() - 0.5f) * SideWidthMeters), 0, (_random.NextSingle() - 0.5f) * SideDepthMeters)),
            Rules = [new Sight(15), _knows(knows), brain],
        });
        World.Attach(who, new Member(_groups[side]));
        _people.Add(who);
        _sides[who] = side;
    }
}
