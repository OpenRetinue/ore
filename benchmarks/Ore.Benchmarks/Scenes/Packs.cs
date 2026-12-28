// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.AI.Packs;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics.Bepu;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Stances;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Benchmarks.Scenes;

/// <summary>What the wolves of <see cref="Packs"/> have.</summary>
public enum PackKind
{
    /// <summary>They fight, each by itself.</summary>
    NoPacks,

    /// <summary>They fight in packs that choose their stance and stand in a formation.</summary>
    Packs,

    /// <summary>The same, and the formation faces the enemy.</summary>
    PacksWithArc,

    /// <summary>They are without enemies and look for nobody.</summary>
    Idle,

    /// <summary>They are without enemies and look for a pack, but nobody fits.</summary>
    Strays,
}

/// <summary>Wolves in 20 camps of six with one hunter each. One wolf dies every half second, and is replaced three seconds later. 50 burrows stand about, which wolves have made.</summary>
public sealed class Packs : IScene
{
    private const int Camps = 20;
    private const int InACamp = 6;
    private const int InARow = 5;
    private const float Spacing = 20;
    private const int Burrows = 50;
    private const int StepsToADeath = SceneParts.TicksPerSecond / 2;
    private const int StepsToTheNext = SceneParts.TicksPerSecond * 3;

    private const string Skills = """
        [
          { "id": "bite", "targets": "enemy", "range": { "most": 1.2 }, "takesPlace": true, "windUp": 0.3, "recovery": 0.5,
            "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 2, "most": 4 }] } }] },
          { "id": "burrow", "targets": "self", "leaves": { "create": "burrow", "until": [] } }
        ]
        """;

    private const string Entities = """
        [
          { "id": "burrow" },
          { "id": "hunter", "body": { "radius": 0.4, "height": 1.8 }, "rules": {
            "sight": { "rule": "ai:sight", "range": 12 }, "home": { "rule": "ai:home" }, "known": { "rule": "abilities:known", "abilities": ["bite"] },
            "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities" }, { "choice": "ai:keep-near", "distance": 1, "speed": 4 }] } } },
          { "id": "wolf", "inherits": "hunter", "rules": { "sight": { "range": 15 } } },
          { "id": "alpha", "inherits": "wolf", "marks": ["alpha"] },
          { "id": "stray", "inherits": "wolf", "rules": { "pack": { "rule": "ai:finds-pack", "what": "pack", "within": 12, "most": 6, "with": "has_mark(alpha)" } } },
          { "id": "pack", "isGroup": true, "rules": {
            "stances": { "rule": "stances:offered", "of": ["guard", "alone", "scatter", "flee"] },
            "chosen": { "rule": "stances:chosen", "from": [
              { "stance": "scatter", "when": "seconds_since_fall < 4" },
              { "stance": "flee", "when": "fallen_share >= 0.5" },
              { "stance": "guard", "members": [{ "if": "has_mark(alpha)" }] },
              { "stance": "alone" }] } } },
          { "id": "facing_pack", "inherits": "pack", "rules": { "stances": { "of": ["facing_guard", "alone", "scatter", "flee"] }, "chosen": { "from": [
              { "stance": "scatter", "when": "seconds_since_fall < 4" },
              { "stance": "flee", "when": "fallen_share >= 0.5" },
              { "stance": "facing_guard", "members": [{ "if": "has_mark(alpha)" }] },
              { "stance": "alone" }] } } }
        ]
        """;

    private const string Stances = """
        [
          { "id": "alone" },
          { "id": "scatter", "members": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
              { "choice": "ai:flee", "within": 6, "speed": 5, "way": { "distance": 6, "leastDistance": 2, "safeDistance": 6 } }] } } },
          { "id": "flee", "members": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
              { "choice": "ai:flee", "within": 15, "speed": 6, "way": { "distance": 12, "leastDistance": 3, "safeDistance": 12 } }] } } },
          { "id": "guard",
            "group": { "formation": { "rule": "ore:formation", "places": [
              { "right": -1, "behind": -2 }, { "right": 1, "behind": -2 }, { "right": -2, "behind": 0 }, { "right": 2, "behind": 0 }, { "right": 0, "behind": 2 }] } },
            "members": { "brain": { "rule": "ai:brain", "priority": 1, "choices": [
              { "choice": "ai:keep-near", "distance": 8, "speed": 5 },
              { "choice": "ai:abilities", "within": 6 },
              { "choice": "ai:keep-near", "distance": 1, "speed": 3 }] } } },
          { "id": "facing_guard", "inherits": "guard", "group": { "faces": { "rule": "ai:faces-enemy" } } }
        ]
        """;

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly EntityDefinitions _definitions;
    private readonly PackKind _kind;
    private readonly FlagKind _isHunter;
    private readonly Life _life;
    private readonly EntityId[] _packs;
    private readonly EntityId[] _wolves = new EntityId[Camps * InACamp];
    private readonly EntityId[] _hunters = new EntityId[Camps];
    private readonly Queue<(int Place, int Step)> _fallen = new();
    private int _step;
    private int _next;

    private Packs(World world, BepuSpatialIndexProvider indexes, EntityDefinitions definitions, PackKind kind, FlagKind isHunter, Life life)
    {
        (World, _indexes, _definitions, _kind, _isHunter, _life) = (world, indexes, definitions, kind, isHunter, life);
        _packs = IsPacks ? [.. Enumerable.Range(0, Camps).Select(_ => world.Create(definitions.Make(new DefinitionId(kind == PackKind.Packs ? "pack" : "facing_pack"))))] : [];
    }

    public World World { get; }

    /// <summary>How many of the wolves are in a pack, to see that the scene is what it says.</summary>
    public int InPacks => _wolves.Count(wolf => World.View.TryGetGroup(wolf, out _));

    private bool IsPacks => _kind is PackKind.Packs or PackKind.PacksWithArc;

    private bool HasHunters => _kind is not (PackKind.Idle or PackKind.Strays);

    public static Packs Create(PackKind kind, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles { ["abilities/all.json"] = Skills, ["entities/all.json"] = Entities, ["stances/all.json"] = Stances });
        RuleSchemaBuilder rules = setup.Rules;
        FlagKind isHunter = rules.States.AddFlag("hunter");
        Life life = rules.AddLife(new StandardLife());
        setup.AddHarmBonuses(life);
        rules.AddMovement(SceneParts.Movement);
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        Operation<FaceFormation, FormationFaced> face = rules.AddFormations(new FormationOptions());
        setup.AddStances();
        setup.AddClocks();
        EntityDefinitions definitions = setup.AddEntities(new EntityOptions
        {
            GetStates = made => made.Id.Value == "hunter" ? [life.WithFull(), isHunter.AsValue()] : made.Body is null ? [] : [life.WithFull()],
        });
        bool Hostile(WorldView world, EntityId one, EntityId other) => world.Exists(one) && world.Exists(other) && world.Has(one, isHunter) != world.Has(other, isHunter);
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = definitions,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = (world, one, other) => world.Has(other, life) && Hostile(world, one, other) },
        });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions { Life = life, CanNotice = (world, one, other) => world.Has(other, life) && Hostile(world, one, other) });
        setup.AddFindingPacks(definitions, Hostile);
        setup.AddFacingEnemies(awareness, face, Hostile);
        setup.AddBrain(new BrainOptions
        {
            Life = life,
            Awareness = awareness,
            Orders = orders,
            IsHostile = Hostile,
            Abilities = abilities,
            GetLeash = static (_, _) => 10,
            IgnoreSeconds = 2,
        });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the packs has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes);
        Packs scene = new(world, indexes, definitions, kind, isHunter, life);
        for (int place = 0; place < scene._wolves.Length; place++)
        {
            scene.PutWolf(place);
        }
        for (int camp = 0; camp < Camps; camp++)
        {
            scene.PutHunter(camp);
        }
        world.Land();
        for (int place = 0; place < Burrows; place++)
        {
            if (abilities.Use(world, scene._wolves[place], abilities.Find(new("burrow"))!, new(scene._wolves[place])) is { } why)
            {
                throw new InvalidOperationException($"No burrow: {why.Reason}.");
            }
        }
        world.Land();
        return scene;
    }

    public void Dispose() => _indexes.Dispose();

    public void Replenish()
    {
        _step++;
        while (_fallen.TryPeek(out (int Place, int Step) first) && _step - first.Step >= StepsToTheNext)
        {
            _fallen.Dequeue();
            World.Remove(_wolves[first.Place]);
            PutWolf(first.Place);
        }
        for (int camp = 0; camp < Camps && HasHunters; camp++)
        {
            if (!World.View.IsUp(_hunters[camp]))
            {
                World.Remove(_hunters[camp]);
                PutHunter(camp);
            }
        }
        for (int place = 0; place < _wolves.Length; place++)
        {
            if (World.View.IsDead(_wolves[place]) && !_fallen.Any(one => one.Place == place))
            {
                _fallen.Enqueue((place, _step));
            }
        }
        if (_step % StepsToADeath == 0)
        {
            // Another camp each time, and each time round another wolf of it.
            int place = (_next % Camps * InACamp) + (_next / Camps % InACamp);
            _next++;
            if (World.View.IsUp(_wolves[place]))
            {
                World.Request(_life.Kill, new Kill(_wolves[place]));
            }
        }
        World.Land();
    }

    private static Vector3 MiddleOf(int camp) => new(((camp % InARow) - ((InARow - 1) / 2f)) * Spacing, 0, ((camp / InARow) - 1.5f) * Spacing);

    private void PutWolf(int place)
    {
        (int camp, int one) = (place / InACamp, place % InACamp);
        string what = _kind == PackKind.Strays ? "stray" : one == 0 ? "alpha" : "wolf";
        EntityId wolf = World.Create(_definitions.Make(new DefinitionId(what), new NavigationPlace(MiddleOf(camp) + new Vector3((one % 3 * 1.5f) - 1.5f, 0, one / 3 * -1.5f))));
        if (IsPacks)
        {
            World.Attach(wolf, new Member(_packs[camp]));
        }
        _wolves[place] = wolf;
    }

    private void PutHunter(int camp)
    {
        if (HasHunters)
        {
            _hunters[camp] = World.Create(_definitions.Make(new DefinitionId("hunter"), new NavigationPlace(MiddleOf(camp) + new Vector3(0, 0, 6))));
        }
    }
}
