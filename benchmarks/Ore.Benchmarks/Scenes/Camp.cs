// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>A camp where the campers hold and swap weapons, call creatures that go after a time, mark each other, answer blows with thorns and have
/// their abilities changed and their cooldowns ended, while lamps turn on a cycle that is started and stopped, creatures are spawned by a command,
/// a gate opens and closes and arrows are shot and bent in their flight.</summary>
public sealed class Camp : IScene
{
    private const int ActionEverySteps = 20;
    private const float RadiusMeters = 8;

    private const string Entities = """
        [
          { "id": "camper", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "camper", "holds": [{ "item": "sword", "slots": ["hand"] }, { "item": "dagger", "slots": ["other_hand"] }] },
          { "id": "wolf", "body": { "radius": 0.4, "height": 1 } },
          { "id": "sword", "isItem": true, "takes": { "weapon": 1 } },
          { "id": "dagger", "isItem": true, "takes": { "weapon": 1 } },
          { "id": "hearth", "body": { "radius": 0.5, "height": 0.5 } },
          { "id": "lamp", "body": { "radius": 0.2, "height": 1 }, "rules": { "flicker": { "rule": "things:cycle", "every": [1, 0.5], "startsAfter": 0.3, "spread": 0.1 } } },
          { "id": "gate", "volume": { "shape": { "kind": "box", "size": [2, 2, 0.5], "facing": 0 } } },
          { "id": "arrow", "projectile": { "speed": 20, "seconds": 2, "radius": 0.1 } }
        ]
        """;

    private const string Level = """
        [
          { "id": "hearth", "what": "hearth", "at": [0, 0, 0] },
          { "id": "gate", "what": "gate", "at": [0, 1, 12] },
          { "id": "lamp_0", "what": "lamp", "at": [0, 0, 8] },
          { "id": "lamp_1", "what": "lamp", "at": [2, 0, 8] },
          { "id": "lamp_2", "what": "lamp", "at": [4, 0, 8] },
          { "id": "lamp_3", "what": "lamp", "at": [6, 0, 8] }
        ]
        """;

    private const string Abilities = """
        [
          { "id": "call", "targets": "point", "range": { "most": 8 }, "windUp": 0.2, "cooldown": { "seconds": 2 }, "leaves": { "create": "wolf", "until": [], "seconds": 1.5 } },
          { "id": "mark", "targets": "other", "range": { "most": 8 }, "windUp": 0.2, "cooldown": { "seconds": 2 }, "leaves": { "attach": { "rule": "stun", "seconds": 5 }, "to": "target", "until": [], "seconds": 1 } },
          { "id": "thorns", "on": "struck", "targets": "other", "range": { "most": 3 }, "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 1 }] } }] }
        ]
        """;

    private static readonly Dictionary<string, JsonElement> SpawnWolves =
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>("""{ "what": "wolf", "count": 2, "at": "hearth" }""")!;

    private static readonly BlowNumbers Blow = new([new HarmRange(new DefinitionId("steel"), 3, 3)]);

    private static readonly string[] KnownNames = ["call", "mark", "thorns"];

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly Random _random;
    private readonly Life _life;
    private readonly Abilities _abilities;
    private readonly KnownAbilities _knows;
    private readonly EntityDefinitions _definitions;
    private readonly Operation<TurnCycle, TurnCycle> _turn;
    private readonly List<EntityId> _campers = [];
    private readonly List<EntityId> _lamps = [];
    private readonly Dictionary<EntityId, EntityId> _changes = [];
    private readonly EntityId _gate;
    private readonly DefinitionId _wolf = new("wolf");
    private readonly DefinitionId _arrowKind = new("arrow");
    private EntityId _arrow;
    private int _steps;

    private Camp(
        World world, BepuSpatialIndexProvider indexes, Life life, Abilities abilities, EntityDefinitions definitions, Operation<TurnCycle, TurnCycle> turn, EntityId gate, KnownAbilities knows, int seed)
    {
        _knows = knows;
        World = world;
        _indexes = indexes;
        _life = life;
        _abilities = abilities;
        _definitions = definitions;
        _turn = turn;
        _gate = gate;
        _random = new Random(seed);
    }

    public World World { get; }

    public IReadOnlyList<EntityId> Campers => _campers;

    public static Camp Create(int campers, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles { ["abilities/all.json"] = Abilities, ["entities/all.json"] = Entities, ["equipment/all.json"] = """[{ "id": "camper", "slots": { "hand": "weapon", "other_hand": "weapon" }, "sets": [["hand"], ["other_hand"]] }]""", ["levels/camp.json"] = Level });
        RuleSchemaBuilder rules = setup.Rules;
        Life life = rules.AddLife(new StandardLife());
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddVolumes(new VolumeOptions());
        rules.AddItems(new ItemOptions());
        rules.AddMovement(SceneParts.Movement);
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        Operation<TurnCycle, TurnCycle> turn = setup.AddClocks();
        ConditionKind stunned = rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        rules.AddRule("stun", 1, new StunRule(stunned));
        rules.AddRule("orders", 1, new CommandsRule(setup.Commands, setup.Facts));
        EntityDefinitions definitions = setup.AddEntities(new EntityOptions { GetStates = _ => [life.WithFull()] });
        setup.AddEquipment(definitions);
        Levels levels = setup.AddLevels(definitions);
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = definitions,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 4,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>>
            {
                ["other"] = (world, one, other) => one != other && world.Has(other, life),
            },
        });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the camp has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes);
        levels.Create(world, "camp");
        world.Land();
        world.View.TryFind(new DefinitionId("gate"), out EntityId gate);
        KnownAbilities knows = new([.. KnownNames.Select(name => new DefinitionReference<AbilityDefinition>(abilities.Find(new(name))!))]);
        Camp camp = new(world, indexes, life, abilities, definitions, turn, gate, knows, seed);
        for (int count = 0; count < campers; count++)
        {
            camp._campers.Add(camp.NewCamper(count));
        }
        for (int count = 0; count < 4; count++)
        {
            world.View.TryFind(new DefinitionId("lamp_" + count.ToString(System.Globalization.CultureInfo.InvariantCulture)), out EntityId lamp);
            camp._lamps.Add(lamp);
        }
        return camp;
    }

    public void Dispose() => _indexes.Dispose();

    public void Replenish()
    {
        World.Land();
        if (++_steps % ActionEverySteps != 0)
        {
            return;
        }
        int round = _steps / ActionEverySteps;
        WorldView view = World.View;
        for (int index = 0; index < _campers.Count; index++)
        {
            EntityId who = _campers[index];
            EntityId other = _campers[(index + 1) % _campers.Count];
            switch ((index + round) % 6)
            {
                case 0:
                    _abilities.Use(World, who, _abilities.Find(new("call"))!, new AbilityTarget(new NavigationPlace(view.GetPlace(who).Position + new Vector3(1, 0, 1))));
                    break;
                case 1:
                    _abilities.Use(World, who, _abilities.Find(new("mark"))!, new AbilityTarget(other));
                    break;
                case 2:
                    World.Request(_life.Strike, new Strike(who, other, Blow));
                    break;
                case 3:
                    if (_changes.Remove(who, out EntityId change))
                    {
                        World.End(change);
                    }
                    _changes[who] = World.Attach(who, new ChangeAbilities(AbilityNumbers.Range) { Add = 1 });
                    World.Attach(who, new EndCooldowns(null));
                    break;
                case 4:
                    World.ChooseSet(new ChooseSet(who, round % 2));
                    break;
                default:
                    SwapWeapon(who, round);
                    break;
            }
        }
        foreach (EntityId lamp in _lamps)
        {
            World.Request(_turn, new TurnCycle(lamp, round % 3 != 0));
        }
        World.ChangeVolume(new ChangeVolume(_gate) { IsOff = round % 2 == 0 });
        ShootAndBend();
        Spawn();
        Rehire(round);
    }

    private void SwapWeapon(EntityId who, int round)
    {
        List<EntityId> held = [];
        World.View.FindHeld(who, held);
        if (held.Count > 0)
        {
            World.MoveItems(new MoveItems([new ItemMove(held[0], who, who) { Slots = round % 2 == 0 ? SlotSet.Of(0) : default }]));
        }
    }

    private EntityId NewCamper(int number)
    {
        Vector3 at = new((number % 10) - 5, 0, (number / 10) - 3);
        EntityId who = World.Create(_definitions.Make(new DefinitionId("camper"), new NavigationPlace(at)));
        World.Attach(who, _knows);
        return who;
    }

    private void ShootAndBend()
    {
        if (_arrow != default && World.Exists(_arrow))
        {
            World.ChangeProjectile(new ChangeProjectile(_arrow, new Vector3(_random.NextSingle() - 0.5f, 0, _random.NextSingle() - 0.5f) * 20));
        }
        _arrow = World.Create(_definitions.MakeShot(_definitions.Find(_arrowKind)!, new Vector3(0, 1, -8), new Vector3(0, 0, -20)));
    }

    // A new camper holds what the definition gives at the start, so that they are given it again and again.
    private void Rehire(int round)
    {
        int index = round % _campers.Count;
        World.Remove(_campers[index]);
        _changes.Remove(_campers[index]);
        _campers[index] = NewCamper(index);
    }

    private void Spawn()
    {
        List<EntityId> near = [];
        World.View.FindNear(Vector3.Zero, RadiusMeters, near);
        foreach (EntityId who in near)
        {
            if (_definitions.TryGet(World.View, who, out EntityDefinition? definition) && definition.Id == _wolf)
            {
                World.Remove(who);
            }
        }
        World.Attach(World.Entity, new Orders("spawn", SpawnWolves));
    }

    private sealed record Orders(string Command, Dictionary<string, JsonElement> Arguments) : RuleParameters;

    private sealed class CommandsRule(GameCommands commands, FactNames names) : Rule<Orders>, IReactTo<Attached>, ICommandGiver
    {
        private readonly GameCommands _commands = commands;
        private readonly FactNames _names = names;

        public void React(RuleContext rule, in Attached happened)
        {
            Orders orders = Parameters(rule);
            if (!_commands.TryRead(orders.Command, orders.Arguments, out PreparedCommand? command, out string? problem))
            {
                rule.ReportError(problem!);
                return;
            }
            command.Start(rule, new FactScope(_names, rule.World), this);
            rule.End();
        }

        public void Follow<TOutcome>(Request<TOutcome> request)
            where TOutcome : struct
        {
        }

        public void FollowRule(RuleContext rule, in Attach attach)
        {
        }
    }
}
