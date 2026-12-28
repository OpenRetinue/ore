// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.AI.Targets;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics.Bepu;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>Bands of callers among whom nothing stays: they summon wolves, poison each other, shoot, let blasts spread and leave mires, and every few seconds the oldest band
/// is gone and a new one comes.</summary>
public sealed class Throng : IScene
{
    private const int InABand = 4;
    private const int UseEverySteps = 20;
    private const int BandEverySteps = 100;
    private const float RingMeters = 7;

    private const string Attributes = """[{ "id": "pace", "is": 1, "least": 0.2 }]""";

    private const string Statuses = """
        [{ "id": "venom", "kind": "poison", "seconds": 4, "values": { "harm": 1 }, "gives": {
             "harm": { "rule": "ore:harm-over-time", "kind": "poison", "amount": "value(harm)" },
             "slow": { "rule": "attributes:change", "of": "pace", "share": -0.2 } } },
         { "id": "haste", "seconds": 2, "gives": { "fast": { "rule": "attributes:change", "of": "pace", "share": 0.2 } } }]
        """;

    private const string Skills = """
        [
          { "id": "bite", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.3, "recovery": 0.3, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 2, "most": 4 }] } }] },
          { "id": "call", "targets": "self", "windUp": 0.1, "leaves": { "create": "wolf", "until": "user", "seconds": 6, "limit": 2, "atLimit": "replacesOldest" } },
          { "id": "sting", "targets": "enemy", "range": { "most": 30 }, "windUp": 0.1, "do": [{ "attach": { "rule": "statuses:active", "status": "venom" }, "to": "target" }] },
          { "id": "hurry", "targets": "self", "do": [{ "attach": { "rule": "statuses:active", "status": "haste" }, "to": "user" }] },
          { "id": "shoot", "targets": "enemy", "range": { "most": 30 }, "windUp": 0.1, "do": [{ "shoot": { "what": "ball" } }], "onHit": [
            { "area": { "sphere": 4, "counts": "enemy", "speed": 10, "do": [{ "strike": { "harm": [{ "kind": "fire", "least": 5, "most": 10 }] } }] } }] },
          { "id": "mire", "targets": "point", "range": { "most": 30 }, "windUp": 0.1, "leaves": { "create": "mire", "until": [], "seconds": 3 } }
        ]
        """;

    private const string Entities = """
        [
          { "id": "caller", "body": { "radius": 0.4, "height": 1.8 }, "rules": {
              "sight": { "rule": "ai:sight", "range": 20, "near": 4 },
              "known": { "rule": "abilities:known", "abilities": ["call", "sting", "hurry", "shoot", "mire"] } } },
          { "id": "wolf", "body": { "radius": 0.4, "height": 1 }, "rules": {
              "sight": { "rule": "ai:sight", "range": 20, "near": 4 },
              "known": { "rule": "abilities:known", "abilities": ["bite"] },
              "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities" }, { "choice": "ai:keep-near", "distance": 4, "speed": 2 }] } } },
          { "id": "ball", "projectile": { "speed": 15, "seconds": 2, "radius": 0.2 } },
          { "id": "mire", "volume": { "shape": { "kind": "box", "size": [6, 2, 6], "facing": 0 } }, "rules": { "slow": { "rule": "attributes:change", "of": "pace", "factor": 0.6 } } }
        ]
        """;

    private static readonly string[] Skill = ["call", "sting", "hurry", "shoot", "mire"];

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly Abilities _abilities;
    private readonly EntityDefinitions _entities;
    private readonly List<EntityId> _callers = [];
    private readonly HashSet<EntityId> _fallen = [];
    private int _steps;
    private int _bands;

    private Throng(World world, BepuSpatialIndexProvider indexes, Abilities abilities, EntityDefinitions entities)
    {
        (World, _indexes, _abilities, _entities) = (world, indexes, abilities, entities);
        world.Events.Listen<Died>(died => _fallen.Add(died.Event.Who));
    }

    public World World { get; }

    public static Throng Create(int people, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = Skills,
            ["attributes/all.json"] = Attributes,
            ["entities/all.json"] = Entities,
            ["statuses/all.json"] = Statuses,
        });
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddVolumes(new VolumeOptions());
        Life life = null!;
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [life.WithFull()] });
        GameAttributes attributes = setup.AddAttributes();
        rules.AddMovement(SceneParts.Movement with { Speed = attributes.AsValue<MoveSpeed>("pace", static asked => asked.Of, static (asked, pace) => asked.Base * pace) });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        setup.AddClocks();
        life = rules.AddLife(new StandardLife());
        setup.AddLifeEffects(life);
        setup.AddStatuses();
        static bool Hostile(WorldView world, EntityId one, EntityId other) =>
            world.Exists(one) && world.Exists(other) && world.TryGetGroup(one, out EntityId ours) && world.TryGetGroup(other, out EntityId theirs) && ours != theirs;
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = (world, one, other) => world.Has(other, life) && Hostile(world, one, other) },
            ChangeCreated = static (world, user, made) => made.Body is not null && world.TryGetGroup(user, out EntityId group) ? made with { Rules = [.. made.Rules, new Member(group)] } : made,
        });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions
        {
            Life = life,
            CanNotice = (world, one, other) => world.Has(other, life) && Hostile(world, one, other),
            Alarms = static (world, one, other) => !Hostile(world, one, other),
        });
        setup.AddBrain(new BrainOptions { Life = life, Awareness = awareness, Orders = orders, IsHostile = Hostile, Abilities = abilities });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the throng has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes);
        Throng throng = new(world, indexes, abilities, entities);
        for (int band = 0; band < Math.Max(2, people / InABand); band++)
        {
            throng.AddBand();
        }
        world.Land();
        return throng;
    }

    public void Dispose() => _indexes.Dispose();

    public void Replenish()
    {
        World.Land();
        World.Events.Deliver();
        foreach (EntityId who in _fallen)
        {
            if (World.Exists(who))
            {
                World.Remove(who);
            }
        }
        _fallen.Clear();
        _steps++;
        if (_steps % BandEverySteps == 0)
        {
            foreach (EntityId who in _callers.Take(InABand).Where(World.Exists))
            {
                World.Remove(who);
            }
            _callers.RemoveRange(0, InABand);
            AddBand();
        }
        World.Land();
        if (_steps % UseEverySteps == 0)
        {
            UseSkills(_steps / UseEverySteps);
        }
    }

    private void UseSkills(int round)
    {
        for (int index = 0; index < _callers.Count; index++)
        {
            EntityId who = _callers[index];
            EntityId other = _callers[(index + InABand) % _callers.Count];
            if (!World.Exists(who) || !World.Exists(other))
            {
                continue;
            }
            string skill = Skill[(round + index) % Skill.Length];
            AbilityTarget target = skill switch
            {
                "call" or "hurry" => new AbilityTarget(who),
                "mire" => new AbilityTarget(World.View.GetPlace(other)),
                _ => new AbilityTarget(other),
            };
            _abilities.Use(World, who, _abilities.Find(new DefinitionId(skill))!, target);
        }
    }

    private void AddBand()
    {
        EntityId group = World.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(1) { Range = 15 }] });
        float angle = _bands++ * 2.4f;
        Vector3 middle = new Vector3(MathF.Cos(angle), 0, MathF.Sin(angle)) * RingMeters;
        for (int index = 0; index < InABand; index++)
        {
            Vector3 at = middle + new Vector3(index % 2 * 1.5f, 0, index / 2 * 1.5f);
            EntityId who = World.Create(_entities.Make(new DefinitionId("caller"), new NavigationPlace(at)));
            World.Attach(who, new Member(group));
            _callers.Add(who);
        }
    }
}
