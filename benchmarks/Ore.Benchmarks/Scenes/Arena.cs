// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using Ore.Characters.Equipment;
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
using Ore.Simulation.Items;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Benchmarks.Scenes;

/// <summary>Bouts of three who wear what they fight with: one with a sword and a shield, one with two blades and an archer behind the first. They dodge,
/// block by skill and stance, wear armour against some kinds of harm, have a bonus from behind, stun each other at times, and change their weapons, and
/// an archer is taken away now and then while their arrow flies. <see cref="Outcomes"/> counts what comes of it, so that a change that stops one of them
/// is noticed.</summary>
public sealed class Arena : IScene
{
    private const int ActionEverySteps = 10;
    private const float BoutMeters = 14;

    private const string Attributes = """
        [
          { "id": "armour", "is": 0 },
          { "id": "slashing_resistance", "is": 0.1 },
          { "id": "block_chance", "is": 0 },
          { "id": "barrier", "is": 0, "gives": [{ "rule": "attributes:change", "of": "block_chance", "add": "wears(shield) ? 0.4 : 0" }] },
          { "id": "duelist", "is": 0, "gives": [{ "rule": "attributes:change", "of": "block_chance", "add": "has_stance(dual) ? 0.4 : 0" }] }
        ]
        """;

    private const string Kinds = """
        [{ "id": "physical" }, { "id": "slashing", "of": "physical", "resisted": "slashing_resistance" }, { "id": "piercing", "of": "physical" }, { "id": "fire" }]
        """;

    private const string Blows = """
        {
          "avoidance": [{ "kind": "dodge", "chance": 0.1 }, { "kind": "block", "end": "blocked", "kept": 0.5, "chance": "behind ? 0 : target.block_chance" }],
          "mitigation": [{ "kind": "armour", "base": "target.armour", "kinds": ["physical"] }, { "kind": "threshold", "least": 1 }],
          "mostResisted": 0.75
        }
        """;

    private const string Hands = """
        {
          "hands": "hand", "grips": ["blade", "shield", "bow"], "strikes": ["blade", "bow"], "fallback": "single",
          "stances": [{ "off": "shield", "stance": "guard" }, { "main": "blade", "off": "blade", "stance": "dual" }]
        }
        """;

    private const string Equipment = """
        [{ "id": "human",
           "slots": { "main": "hand", "off": "hand", "other_main": "hand", "other_off": "hand", "body": "chest", "ring_left": "finger", "ring_right": "finger" },
           "sets": [["main", "off"], ["other_main", "other_off"]] }]
        """;

    private const string Entities = """
        [
          { "id": "guard", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "attributes": { "barrier": 1 }, "holds": [
            { "item": "sword", "slots": ["main"] }, { "item": "shield", "slots": ["off"] }, { "item": "axe", "slots": ["other_main", "other_off"] }, { "item": "plate", "worn": true }] },
          { "id": "duelist", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "attributes": { "duelist": 1 }, "holds": [
            { "item": "sword", "slots": ["main"] }, { "item": "torch", "slots": ["off"] }, { "item": "sword", "slots": ["other_main"] }, { "item": "shield", "slots": ["other_off"] },
            { "item": "knave_ring", "worn": true }] },
          { "id": "archer", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [
            { "item": "bow", "slots": ["main", "off"] }, { "item": "knave_ring", "worn": true }, { "item": "heavy_ring", "worn": true }, { "item": "plate", "worn": true }] },
          { "id": "sword", "isItem": true, "takes": { "hand": 1 }, "marks": ["blade"] },
          { "id": "torch", "isItem": true, "takes": { "hand": 1 }, "marks": ["blade"] },
          { "id": "axe", "isItem": true, "takes": { "hand": 2 }, "marks": ["blade"] },
          { "id": "bow", "isItem": true, "takes": { "hand": 2 }, "marks": ["bow"] },
          { "id": "shield", "isItem": true, "takes": { "hand": 1 }, "marks": ["shield"] },
          { "id": "plate", "isItem": true, "takes": { "chest": 1 }, "rules": { "armour": { "rule": "attributes:change", "of": "armour", "add": 2 } } },
          { "id": "knave_ring", "isItem": true, "takes": { "finger": 1 }, "rules": { "bonus": { "rule": "ore:harm-bonus", "share": 1, "when": "behind" } } },
          { "id": "heavy_ring", "isItem": true, "takes": { "finger": 1 }, "needs": [{ "if": "armour > 100", "reason": "too_heavy" }], "rules": { "bonus": { "rule": "ore:harm-bonus", "share": 100 } } },
          { "id": "arrow", "projectile": { "speed": 12, "seconds": 2, "radius": 0.1 } }
        ]
        """;

    private const string Skills = """
        [
          { "id": "slash", "targets": "enemy", "range": { "most": 3 }, "windUp": 0.1, "recovery": 0.1, "do": [{ "strike": { "weapons": "alternate" } }] },
          { "id": "flurry", "targets": "enemy", "range": { "most": 3 }, "windUp": 0.1, "recovery": 0.1, "do": [{ "strike": { "weapons": "all" } }] },
          { "id": "shoot", "targets": "enemy", "range": { "most": 12 }, "windUp": 0.1, "recovery": 0.1, "do": [{ "shoot": { "what": "arrow" } }], "onHit": [{ "strike": {} }] },
          { "id": "daze", "on": "strikes", "targets": "enemy", "range": { "most": 12 }, "chance": 0.3, "hits": { "reach": "both" },
            "do": [{ "attach": { "rule": "ore:hold", "condition": "stunned", "seconds": 0.4 }, "to": "target" }] }
        ]
        """;

    private static readonly DefinitionId Slash = new("slash");
    private static readonly DefinitionId Flurry = new("flurry");
    private static readonly DefinitionId Shoot = new("shoot");
    private static readonly DefinitionId Fire = new("fire");
    private static readonly DefinitionId Slashing = new("slashing");
    private static readonly DefinitionId Dual = new("dual");
    private static readonly DefinitionId Guarding = new("guard");

    // The most that a bow does without a bonus.
    private const double BowMost = 10;

    private static readonly Dictionary<DefinitionId, BlowNumbers> Weapons = new()
    {
        [new("sword")] = new([new HarmRange(new("slashing"), 8, 12)], CriticalChance: 0.1),
        [new("torch")] = new([new HarmRange(new("fire"), 4, 6)]),
        [new("axe")] = new([new HarmRange(new("slashing"), 12, 18)]),
        [new("bow")] = new([new HarmRange(new("piercing"), 6, BowMost)]),
    };

    private static readonly string[] Roles = ["guard", "duelist", "archer"];

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly Life _life;
    private readonly Abilities _abilities;
    private readonly EntityDefinitions _definitions;
    private readonly Hands _hands;
    private readonly KnownAbilities _knows;
    private readonly List<EntityId> _people = [];
    private readonly HashSet<EntityId> _fallen = [];
    private readonly HashSet<EntityId> _taken = [];
    private readonly List<EntityId> _tried;
    private readonly HashSet<EntityId> _heldNow = [];
    private readonly HashSet<EntityId> _struckByTaken = [];
    private readonly Dictionary<string, int> _outcomes = new()
    {
        ["hit"] = 0,
        ["dodged"] = 0,
        ["blocked with a shield"] = 0,
        ["blocked with two blades"] = 0,
        ["critical"] = 0,
        ["struck with the main hand"] = 0,
        ["struck with the off hand"] = 0,
        ["armour lowered steel"] = 0,
        ["fire went through armour"] = 0,
        ["arrow with the bonus from behind"] = 0,
        ["arrow without it"] = 0,
        ["stunned"] = 0,
        ["stun resisted"] = 0,
        ["arrow hit after its archer was gone"] = 0,
        ["stunned by an archer who was gone"] = 0,
        ["died"] = 0,
    };

    private int _steps;
    private int _shots;

    private Arena(World world, BepuSpatialIndexProvider indexes, Life life, Abilities abilities, EntityDefinitions definitions, Hands hands, List<EntityId> tried)
    {
        _tried = tried;
        World = world;
        _indexes = indexes;
        _life = life;
        _abilities = abilities;
        _definitions = definitions;
        _hands = hands;
        _knows = new([new DefinitionReference<AbilityDefinition>(abilities.Find(new("daze"))!)]);
        Listen();
    }

    public World World { get; }

    /// <summary>How often each outcome came about that the scene is made for. One that stays 0 is a fault.</summary>
    public IReadOnlyDictionary<string, int> Outcomes => _outcomes;

    /// <summary>What must never happen and did.</summary>
    public List<string> Wrong { get; } = [];

    public static Arena Create(int people, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = Skills,
            ["attributes/all.json"] = Attributes,
            ["combat/blows.json"] = Blows,
            ["entities/all.json"] = Entities,
            ["equipment/all.json"] = Equipment,
            ["harm/all.json"] = Kinds,
            ["items/hands.json"] = Hands,
        });
        RuleSchemaBuilder rules = setup.Rules;
        List<EntityId> tried = [];
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddItems(new ItemOptions());
        rules.AddMovement(SceneParts.Movement);
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        setup.AddClocks();
        Life life = null!;
        EntityDefinitions definitions = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [life.WithFull()] });
        setup.AddAttributes();
        life = rules.AddLife(new StandardLife(), steps: setup.AddBlowSteps(), kinds: setup.AddHarmKinds());
        setup.AddHarmBonuses(life);
        setup.AddHolds(rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true }));
        rules.AddRule("steadfast", 1, new SteadfastRule(tried));
        setup.AddEquipment(definitions);
        Hands hands = setup.AddHands(definitions);
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = definitions,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            GetWeapon = (world, user, index) => hands.TryFindWeapon(world, user, index, out EntityId weapon) && definitions.TryGet(world, weapon, out EntityDefinition? definition)
                ? new WeaponBlow(weapon, Weapons[definition.Id])
                : null,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>>
            {
                ["enemy"] = (world, one, other) => one != other && world.Has(other, life),
            },
        });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            throw new InvalidOperationException("The content of the arena has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes);
        Arena arena = new(world, indexes, life, abilities, definitions, hands, tried);
        for (int index = 0; index < people / Roles.Length * Roles.Length; index++)
        {
            arena._people.Add(arena.Make(index));
        }
        world.Land();
        return arena;
    }

    public void Dispose() => _indexes.Dispose();

    /// <summary>Delivers what the last step told, puts somebody new in the place of each who fell or was taken away, and gives orders. Call it between
    /// steps.</summary>
    public void Replenish()
    {
        World.Events.Deliver();
        _steps++;
        foreach (EntityId who in _tried)
        {
            // One that took is still there after the step.
            if (!_heldNow.Contains(who) && !_fallen.Contains(who))
            {
                Count("stun resisted");
            }
        }
        _tried.Clear();
        for (int index = 0; index < _people.Count; index++)
        {
            if (_fallen.Contains(_people[index]) || _taken.Contains(_people[index]))
            {
                World.Remove(_people[index]);
                _people[index] = Make(index);
            }
        }
        _fallen.Clear();
        _taken.Clear();
        _heldNow.Clear();
        _struckByTaken.Clear();
        World.Land();
        if (_steps % ActionEverySteps == 0)
        {
            Order(_steps / ActionEverySteps);
        }
    }

    private void Order(int round)
    {
        for (int bout = 0; bout < _people.Count; bout += Roles.Length)
        {
            (EntityId guard, EntityId duelist, EntityId archer) = (_people[bout], _people[bout + 1], _people[bout + 2]);
            int turn = round + bout;
            Use(guard, Slash, duelist);
            Use(duelist, turn % 2 == 0 ? Slash : Flurry, guard);
            // The guard has their back to the archer, and the duelist their face.
            Use(archer, Shoot, turn % 3 == 0 ? duelist : guard);
            if (turn % 8 == 0)
            {
                EntityId changes = turn % 16 == 0 ? guard : duelist;
                World.ChooseSet(new ChooseSet(changes, 1 - World.View.GetChosenSet(changes)));
            }
        }
    }

    private void Use(EntityId who, DefinitionId ability, EntityId target) => _abilities.Use(World, who, _abilities.Find(ability)!, new AbilityTarget(target));

    private EntityId Make(int index)
    {
        Vector3 bout = new(((index / Roles.Length % 6) - 2.5f) * BoutMeters, 0, ((index / Roles.Length / 6) - 2.5f) * BoutMeters);
        Vector3 at = (index % Roles.Length) switch
        {
            0 => Vector3.Zero,
            1 => new Vector3(0, 0, 1.3f),
            _ => new Vector3(-4, 0, -5),
        };
        EntityId who = World.Create(_definitions.Make(new DefinitionId(Roles[index % Roles.Length]), new NavigationPlace(bout + at)));
        World.Attach(who, _knows);
        World.Attach(who, new Steadfast());
        return who;
    }

    private void Count(string outcome) => _outcomes[outcome]++;

    private void Listen()
    {
        World.Events.Listen<Died>(happened =>
        {
            _fallen.Add(happened.Event.Who);
            Count("died");
        });
        World.Events.Listen<AbilityUsed>(happened =>
        {
            // Every seventh archer is gone before the arrow lands.
            if (happened.Event.Ability == Shoot && ++_shots % 7 == 0)
            {
                _taken.Add(happened.Event.User);
            }
        });
        World.Events.Listen<Attacked>(happened => Note(happened.Event.Outcome));
        World.Events.Listen<Attached>(happened =>
        {
            if (World.View.Exists(happened.Rule) && World.View.GetParameters(happened.Rule) is Hold)
            {
                _heldNow.Add(happened.Target);
            }
        });
        World.Events.Listen<ConditionBegan>(happened =>
        {
            Count("stunned");
            if (_struckByTaken.Contains(happened.Target))
            {
                Count("stunned by an archer who was gone");
            }
        });
    }

    private void Note(in HarmOutcome outcome)
    {
        WorldView view = World.View;
        HarmContext context = outcome.Context;
        bool isArrow = context.Ability == Shoot;
        switch (outcome.Result.End)
        {
            case BlowEnd.Dodged:
                Count("dodged");
                break;
            case BlowEnd.Blocked:
                NoteBlock(_hands.GetStance(view, context.Target));
                break;
            case BlowEnd.Hit:
                Count("hit");
                break;
        }
        if (!outcome.Hits)
        {
            return;
        }
        if (outcome.Result.IsCritical)
        {
            Count("critical");
        }
        if (!isArrow)
        {
            Count(view.Exists(context.Means) && view.GetSlots(context.Means).Contains(view.GetChosenSet(context.Source) * 2) ? "struck with the main hand" : "struck with the off hand");
        }
        else if (!view.Exists(context.Source))
        {
            Count("arrow hit after its archer was gone");
            _struckByTaken.Add(context.Target);
        }
        foreach (HarmPart part in outcome.Parts)
        {
            NoteArmour(part);
            if (isArrow)
            {
                bool hasBonus = part.BeforeResistance > BowMost;
                Count(hasBonus ? "arrow with the bonus from behind" : "arrow without it");
                if (part.BeforeResistance > 2 * BowMost)
                {
                    Wrong.Add(string.Create(CultureInfo.InvariantCulture, $"An arrow did {part.BeforeResistance}, as with the bonus of a ring that sleeps."));
                }
            }
        }
    }

    private void NoteBlock(DefinitionId stance)
    {
        if (stance == Guarding)
        {
            Count("blocked with a shield");
        }
        else if (stance == Dual)
        {
            Count("blocked with two blades");
        }
        else
        {
            Wrong.Add($"Somebody blocked in the stance '{stance}'.");
        }
    }

    private void NoteArmour(in HarmPart part)
    {
        double left = part.Kind == Slashing ? part.BeforeResistance * 0.9 : part.BeforeResistance;
        if (part.Kind != Fire)
        {
            if (part.AfterResistance < left - 0.01)
            {
                Count("armour lowered steel");
            }
        }
        else if (part.AfterResistance < left - 0.01)
        {
            Wrong.Add("Armour against steel has lowered fire.");
        }
        else
        {
            Count("fire went through armour");
        }
    }

    private sealed record Steadfast : RuleParameters;

    // Holds do not always take. It is asked once for each.
    private sealed class SteadfastRule(List<EntityId> tried) : Rule<Steadfast>, IContribute<HoldResistance>
    {
        private readonly List<EntityId> _tried = tried;

        public void Contribute(RuleAnswer rule, in HoldResistance question, Role role, Contributions to)
        {
            if (role.IsTarget)
            {
                _tried.Add(question.Target);
                to.Add(0.4);
            }
        }
    }
}
