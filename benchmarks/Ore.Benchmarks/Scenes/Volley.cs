// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Hitboxes;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Benchmarks.Scenes;

/// <summary>How the group of a <see cref="Volley"/> meets the shots at its members.</summary>
public enum VolleyAnswer
{
    /// <summary>Nothing in it looks at a shot at somebody else.</summary>
    None,

    /// <summary>All have an ability for a friend at whom a shot is aimed, so that each shot lets the whole group decide.</summary>
    Cover,

    /// <summary>Every fourth stands guard over the three beside them.</summary>
    Guards,
}

/// <summary>A group under fire of as many archers, who stand out of its reach. Without an answer every eighth in it is a beast that ducks when it helps, with a hitbox that follows its clips. <see cref="Replenish"/> puts somebody new in the place of each who fell.</summary>
public sealed class Volley : IScene
{
    private const int InARow = 8;
    private const int PerBeast = 8;
    private const int PerGuard = 4;
    private const float GuardMeters = 5;
    private const float Spacing = 1.5f;
    private const float DistanceMeters = 14;

    private const string Shot = """
        { "id": "shot", "targets": "enemy", "range": { "most": 30 }, "windUp": 0.5, "recovery": 0.5, "do": [{ "shoot": { "what": "arrow" } }],
          "onHit": [{ "strike": { "harm": [{ "kind": "steel", "least": 3, "most": 6 }] } }] }
        """;

    private const string Entities = """
        [{ "id": "arrow", "projectile": { "speed": 15, "seconds": 3, "radius": 0.05 } },
         { "id": "beast", "body": { "radius": 0.4, "height": 1.8 }, "hitbox": { "size": [0.8, 1.8, 1.4] }, "clipHitboxes": "beast" }]
        """;

    private const string Hitboxes = """
        [{ "id": "beast", "clips": {
           "stand": { "seconds": 2, "boxes": [{ "size": [0.8, 1.8, 1.4] }] },
           "duck": { "seconds": 0.4, "boxes": [{ "size": [0.8, 1.8, 1.4] }, { "at": 0.5, "size": [0.8, 1, 2], "offset": { "ahead": 0.3 } }, { "at": 1, "size": [0.8, 1.8, 1.4] }] } } }]
        """;

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly Life _life;
    private readonly EntityDefinitions _entities;
    private readonly FlagKind _red;
    private readonly KnownAbilities[] _knows;
    private readonly VolleyAnswer _answer;
    private readonly EntityId[] _groups = new EntityId[2];
    private readonly EntityId[] _people;
    private readonly List<EntityId> _fallen = [];

    private Volley(World world, BepuSpatialIndexProvider indexes, Life life, EntityDefinitions entities, FlagKind red, KnownAbilities[] knows, VolleyAnswer answer, int people)
    {
        World = world;
        _indexes = indexes;
        _life = life;
        _entities = entities;
        _red = red;
        _knows = knows;
        _answer = answer;
        _people = new EntityId[people];
    }

    public World World { get; }

    /// <param name="perSide">How many are in the group, and how many archers shoot at it.</param>
    /// <param name="seed">The seed of what happens.</param>
    /// <param name="answer">How the group meets the shots.</param>
    public static Volley Create(int perSide, int seed = 1, VolleyAnswer answer = VolleyAnswer.None)
    {
        string when = answer == VolleyAnswer.Cover ? "target.seconds_to_shot < 1" : "target.life_share < 0.5";
        string help = $$"""
            { "id": "help", "targets": "friend", "refuses": "self", "range": { "most": 4 }, "windUp": 0.2, "recovery": 0.2, "cooldown": { "seconds": 2 },
              "ai": { "if": "{{when}}" }, "do": [{ "gives": { "life": 5 }, "to": "target" }] }
            """;
        GameSetup setup = new(new MemoryContentFiles { ["abilities/all.json"] = $"[{Shot}, {help}]", ["entities/all.json"] = Entities, ["hitboxes/all.json"] = Hitboxes });
        RuleSchemaBuilder rules = setup.Rules;
        FlagKind red = rules.States.AddFlag("red");
        Life life = rules.AddLife(new StandardLife());
        setup.AddHarmBonuses(life);
        rules.AddMovement(SceneParts.Movement);
        bool Hostile(WorldView world, EntityId one, EntityId other) => world.Exists(one) && world.Exists(other) && world.Has(one, red) != world.Has(other, red);
        // The rows behind shoot over those in front of them.
        rules.AddProjectiles(new ProjectileOptions { Meets = (world, shot, other) => Hostile(world, world.GetProjectile(shot).Shooter, other) });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        setup.AddClocks();
        EntityDefinitions entities = setup.AddEntities(new EntityOptions { GetStates = _ => [] });
        setup.AddClipHitboxes(static (world, who, _) => Abilities.TryGetProgress(world, who, out AbilityProgress progress)
            ? new ClipMoment("duck", progress.Seconds + (progress.Stage == AbilityStage.WindUp ? 0 : 0.2f), 1, Repeats: false)
            : new ClipMoment("stand", 0, 1, Repeats: true));
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            Amounts = new Dictionary<string, Amount> { ["life"] = life },
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>>
            {
                ["enemy"] = (world, one, other) => world.Has(other, life) && Hostile(world, one, other),
                ["friend"] = (world, one, other) => world.Has(other, life) && !Hostile(world, one, other),
            },
        });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions
        {
            Life = life,
            CanNotice = (world, one, other) => world.Has(other, life) && Hostile(world, one, other),
        });
        setup.AddBrain(new BrainOptions
        {
            Life = life,
            Awareness = awareness,
            Orders = orders,
            IsHostile = Hostile,
            Abilities = abilities,
            IgnoreSeconds = 2,
        });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the volley has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes);
        KnownAbilities Knows(string id) => new([new DefinitionReference<AbilityDefinition>(abilities.Find(new(id))!)]);
        Volley volley = new(world, indexes, life, entities, red, [Knows("help"), Knows("shot")], answer, perSide * 2);
        for (int side = 0; side < 2; side++)
        {
            volley._groups[side] = world.Create(new NewEntity { IsGroup = true });
        }
        world.Events.Listen<Died>(died => volley._fallen.Add(died.Event.Who));
        for (int place = 0; place < volley._people.Length; place++)
        {
            volley.Fill(place);
        }
        world.Land();
        volley.Guard();
        return volley;
    }

    public void Dispose() => _indexes.Dispose();

    public void Replenish()
    {
        World.Events.Deliver();
        if (_fallen.Count == 0)
        {
            return;
        }
        foreach (EntityId who in _fallen)
        {
            int place = Array.IndexOf(_people, who);
            World.Remove(who);
            Fill(place);
        }
        World.Land();
        Guard();
        _fallen.Clear();
    }

    private void Fill(int place)
    {
        int perSide = _people.Length / 2;
        (int side, int number) = (place / perSide, place % perSide);
        float row = (number / InARow * Spacing) + (DistanceMeters / 2);
        Vector3 at = new((number % InARow * Spacing) - (Spacing * (InARow - 1) / 2), 0, side == 0 ? -row : row);
        NewEntity made = _answer == VolleyAnswer.None && side == 0 && number % PerBeast == 0 ? _entities.Make(new DefinitionId("beast"), new(at)) : new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new(at) };
        EntityId who = World.Create(made with
        {
            States = [.. made.States, _life.WithFull(), .. side == 0 ? new[] { _red.AsValue() } : []],
            Rules = [new Sight(40), _knows[side], new Brain([new UseAbilities()]) { ReactionSeconds = 0.2f }],
        });
        World.Attach(who, new Member(_groups[side]));
        _people[place] = who;
    }

    // Whoever stands guard, or is guarded, may be new.
    private void Guard()
    {
        if (_answer != VolleyAnswer.Guards)
        {
            return;
        }
        List<EntityId> rules = [];
        for (int place = 0; place < _people.Length / 2; place++)
        {
            EntityId guard = _people[place / PerGuard * PerGuard];
            rules.Clear();
            World.View.FindRules(_people[place], rules);
            if (guard != _people[place] && !rules.Any(rule => World.View.GetParameters(rule) is Guarded && World.View.GetSource(rule) == guard))
            {
                World.Attach(new Attach(_people[place], new Guarded(GuardMeters)) { Source = guard });
            }
        }
        World.Land();
    }
}
