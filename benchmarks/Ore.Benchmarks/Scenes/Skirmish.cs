// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.AI.Threats;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics.Bepu;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Benchmarks.Scenes;

/// <summary>Small fights of a guard, a healer and an archer against two assassins, who prefer healers and the weak while the guard draws their threat.
/// <see cref="Outcomes"/> counts whom the assassins go for and who falls, to see what the threat of the guard does.</summary>
public sealed class Skirmish : IScene
{
    private const int InARow = 4;
    private const float Spacing = 22;

    private const string Skills = """
        [
          { "id": "bash", "targets": "enemy", "range": { "most": 1.5 }, "takesPlace": true, "windUp": 0.4, "recovery": 0.6,
            "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 6, "most": 10 }] } }] },
          { "id": "challenge", "targets": "enemy", "range": { "most": 8 }, "windUp": 0.2, "recovery": 0.2, "cooldown": { "seconds": 4 }, "ai": { "weight": 4 },
            "do": [{ "command": "change_threat", "who": "target", "of": "user", "shareOfGreatest": 1.5 }] },
          { "id": "mend", "targets": "friend", "range": { "most": 10 }, "windUp": 0.4, "recovery": 0.4, "cooldown": { "seconds": 1.5 },
            "ai": { "if": "target.life_share < 0.8", "weight": "2 - target.life_share" }, "do": [{ "gives": { "life": 20 }, "to": "target" }] },
          { "id": "shot", "targets": "enemy", "range": { "most": 8 }, "windUp": 0.5, "recovery": 0.5,
            "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 6, "most": 10 }] } }] },
          { "id": "stab", "targets": "enemy", "range": { "most": 1.5 }, "takesPlace": true, "windUp": 0.3, "recovery": 0.5,
            "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 8, "most": 12 }] } }] }
        ]
        """;

    private const string Entities = """
        [
          { "id": "fighter", "body": { "radius": 0.4, "height": 1.8 }, "rules": {
            "sight": { "rule": "ai:sight", "range": 12 }, "home": { "rule": "ai:home" },
            "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:abilities" }, { "choice": "ai:keep-near", "distance": 1, "speed": 4 }] } } },
          { "id": "plain_guard", "inherits": "fighter", "rules": { "known": { "rule": "abilities:known", "abilities": ["bash"] } } },
          { "id": "guard", "inherits": "fighter", "rules": {
            "known": { "rule": "abilities:known", "abilities": ["bash", "challenge"] },
            "draws": { "rule": "ai:threat-bonus", "of": "made", "factor": 3 } } },
          { "id": "healer", "inherits": "fighter", "marks": ["healer"], "rules": { "known": { "rule": "abilities:known", "abilities": ["mend"] } } },
          { "id": "archer", "inherits": "fighter", "rules": { "known": { "rule": "abilities:known", "abilities": ["shot"] } } },
          { "id": "assassin", "inherits": "fighter", "rules": {
            "known": { "rule": "abilities:known", "abilities": ["stab"] },
            "brain": { "rule": "ai:brain", "choices": [
              { "choice": "ai:abilities", "within": 20, "prefers": {
                "threat": "threat_share",
                "near": "0.3 * nearness",
                "weak": "0.5 * (1 - target.life_share)",
                "healer": "target.has_mark(healer) ? 0.6 : 0",
                "fresh": "seconds_since_threat < 5 ? 0.2 : 0" } },
              { "choice": "ai:keep-near", "distance": 1, "speed": 4 }] } } }
        ]
        """;

    private static readonly DefinitionId Assassin = new("assassin");
    private static readonly string[] Roles = ["guard", "healer", "archer", "assassin", "assassin"];
    private static readonly Vector3[] Starts = [new(0, 0, 0), new(-1.5f, 0, -5), new(1.5f, 0, -5), new(-2, 0, 5), new(2, 0, 5)];

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly EntityDefinitions _definitions;
    private readonly Brains _brains;
    private readonly bool _guardDrawsThreat;
    private readonly List<EntityId> _people = [];
    private readonly List<EntityId> _groups = [];
    private readonly List<EntityId> _lastTargets = [];
    private readonly Dictionary<EntityId, int> _places = [];
    private readonly List<EntityId> _fallen = [];
    private readonly Dictionary<string, int> _outcomes = new()
    {
        ["on the guard"] = 0,
        ["on the healer"] = 0,
        ["on the archer"] = 0,
        ["on nobody"] = 0,
        ["changed"] = 0,
        ["guard fell"] = 0,
        ["healer fell"] = 0,
        ["archer fell"] = 0,
        ["assassin fell"] = 0,
    };

    private Skirmish(World world, BepuSpatialIndexProvider indexes, EntityDefinitions definitions, Brains brains, bool guardDrawsThreat)
    {
        World = world;
        _indexes = indexes;
        _definitions = definitions;
        _brains = brains;
        _guardDrawsThreat = guardDrawsThreat;
    }

    public World World { get; }

    /// <summary>In how many steps the assassins were on whom, each counted for itself, how often one left somebody alive for another, and who fell.</summary>
    public IReadOnlyDictionary<string, int> Outcomes => _outcomes;

    /// <param name="people">How many people there are, five to a fight.</param>
    /// <param name="seed">The seed of what happens.</param>
    /// <param name="guardDrawsThreat">Whether the guard makes more threat than others and challenges the assassins.</param>
    public static Skirmish Create(int people, int seed = 1, bool guardDrawsThreat = true)
    {
        GameSetup setup = new(new MemoryContentFiles { ["abilities/all.json"] = Skills, ["entities/all.json"] = Entities });
        RuleSchemaBuilder rules = setup.Rules;
        FlagKind red = rules.States.AddFlag("red");
        Life life = rules.AddLife(new StandardLife());
        setup.AddHarmBonuses(life);
        rules.AddMovement(SceneParts.Movement);
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        setup.AddClocks();
        EntityDefinitions definitions = setup.AddEntities(new EntityOptions
        {
            GetStates = made => made.Id == Assassin ? [life.WithFull(), red.AsValue()] : [life.WithFull()],
        });
        bool Hostile(WorldView world, EntityId one, EntityId other) => world.Exists(one) && world.Exists(other) && world.Has(one, red) != world.Has(other, red);
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = definitions,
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
        setup.AddThreat(awareness);
        Brains brains = setup.AddBrain(new BrainOptions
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
            throw new InvalidOperationException("The content of the skirmish has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes);
        Skirmish skirmish = new(world, indexes, definitions, brains, guardDrawsThreat);
        for (int place = 0; place < people / Roles.Length * Roles.Length; place++)
        {
            if (place % Roles.Length == 0)
            {
                // The party and the assassins, so that a healer finds friends.
                skirmish._groups.Add(world.Create(new NewEntity { IsGroup = true }));
                skirmish._groups.Add(world.Create(new NewEntity { IsGroup = true }));
            }
            skirmish._people.Add(default);
            skirmish._lastTargets.Add(default);
            skirmish.Fill(place);
        }
        world.Events.Listen<Died>(died => skirmish._fallen.Add(died.Event.Who));
        world.Land();
        return skirmish;
    }

    public void Dispose() => _indexes.Dispose();

    /// <summary>Counts, and puts somebody new in the place of each who fell.</summary>
    public void Replenish()
    {
        World.Events.Deliver();
        for (int place = 0; place < _people.Count; place++)
        {
            if (Roles[place % Roles.Length] == Assassin.Value && !_fallen.Contains(_people[place]))
            {
                Count(place, _brains.FindTarget(World.View, _people[place]));
            }
        }
        foreach (EntityId who in _fallen)
        {
            if (_places.Remove(who, out int place))
            {
                _outcomes[$"{Roles[place % Roles.Length]} fell"]++;
                World.Remove(who);
                Fill(place);
            }
        }
        _fallen.Clear();
        World.Land();
    }

    private void Count(int place, EntityId target)
    {
        if (!_places.TryGetValue(target, out int whom))
        {
            _outcomes["on nobody"]++;
            return;
        }
        _outcomes[$"on the {Roles[whom % Roles.Length]}"]++;
        EntityId last = _lastTargets[place];
        if (last != target && _places.ContainsKey(last) && !_fallen.Contains(last))
        {
            _outcomes["changed"]++;
        }
        _lastTargets[place] = target;
    }

    private void Fill(int place)
    {
        (int fight, int role) = (place / Roles.Length, place % Roles.Length);
        Vector3 middle = new((fight % InARow * Spacing) - (Spacing * (InARow - 1) / 2), 0, (fight / InARow * Spacing) - Spacing);
        string id = role == 0 && !_guardDrawsThreat ? "plain_guard" : Roles[role];
        EntityId who = World.Create(_definitions.Make(new DefinitionId(id), new NavigationPlace(middle + Starts[role])));
        World.Attach(who, new Member(_groups[(fight * 2) + (id == Assassin.Value ? 1 : 0)]));
        _people[place] = who;
        _lastTargets[place] = default;
        _places[who] = place;
    }
}
