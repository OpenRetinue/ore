// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.AI.Moods;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.Benchmarks.Scenes;

/// <summary>Two companies that fight with melee blows, each with a leader whom the others guard and who changes, a home for each, anger that
/// fixes on one enemy, taunts, an alarm that goes through the company and whoever strays too far from where they belong leaving an enemy alone.
/// <see cref="Replenish"/> puts a new fighter in the place of each that fell.</summary>
public sealed class Company : IScene
{
    private const float SideDistanceMeters = 6;
    private const float SideWidthMeters = 16;
    private const float SideDepthMeters = 30;
    private const int ChangeEverySteps = 40;

    private const string Abilities = """
        [{ "id": "blow", "targets": "enemy", "range": { "most": 1 }, "takesPlace": true, "windUp": 0.4, "recovery": 0.4, "repeats": true,
           "do": [{ "strike": { "harm": [{ "kind": "steel", "least": 6, "most": 14 }] } }] }]
        """;

    private readonly Random _random;
    private readonly BepuSpatialIndexProvider _indexes;
    private readonly Life _life;
    private readonly FlagKind _red;
    private readonly GameMoods _moods;
    private readonly GameStatuses _statuses;
    private readonly KnownAbilities _knows;
    private readonly EntityId[] _groups = new EntityId[2];
    private readonly List<EntityId>[] _sides = [[], []];
    private readonly List<EntityId> _fallen = [];
    private int _turn;

    private Company(World world, BepuSpatialIndexProvider indexes, Life life, FlagKind red, GameMoods moods, GameStatuses statuses, KnownAbilities knows, int seed)
    {
        World = world;
        _indexes = indexes;
        _life = life;
        _red = red;
        _moods = moods;
        _statuses = statuses;
        _knows = knows;
        _random = new Random(seed);
    }

    public World World { get; }

    public Life Life => _life;

    public int Replaced { get; private set; }

    public IReadOnlyList<EntityId> Side(int side) => _sides[side];

    public static Company Create(int perSide, int seed = 1)
    {
        GameSetup setup = new(new MemoryContentFiles { ["abilities/all.json"] = Abilities, ["entities/all.json"] = "[]", ["moods/all.json"] = SceneParts.Moods, ["statuses/all.json"] = SceneParts.Statuses });
        RuleSchemaBuilder rules = setup.Rules;
        FlagKind red = rules.States.AddFlag("red");
        Life life = rules.AddLife(new StandardLife());
        rules.AddMovement(SceneParts.Movement);
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddGroups(new GroupOptions());
        bool Hostile(WorldView world, EntityId one, EntityId other) => world.Exists(one) && world.Exists(other) && world.Has(one, red) != world.Has(other, red);
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = setup.AddEntities(new EntityOptions { GetStates = _ => [] }),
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
            Alarms = (world, one, other) => !Hostile(world, one, other),
        });
        Brains brains = setup.AddBrain(new BrainOptions
        {
            Life = life,
            Awareness = awareness,
            Orders = orders,
            IsHostile = Hostile,
            MakeAttack = static (_, _, _) => null,
            Abilities = abilities,
            GetLeash = static (_, _) => 10,
            IgnoreSeconds = 2,
        });
        GameStatuses statuses = setup.AddStatuses();
        GameMoods moods = setup.AddMoods(brains, statuses);
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the company has problems: " + string.Join(" ", problems));
        }
        World world = SceneParts.Open(schema, seed, out BepuSpatialIndexProvider indexes);
        KnownAbilities knows = new([new DefinitionReference<AbilityDefinition>(abilities.Find(new("blow"))!)]);
        Company company = new(world, indexes, life, red, moods, statuses, knows, seed);
        world.Events.Listen<Died>(died => company._fallen.Add(died.Event.Who));
        for (int side = 0; side < 2; side++)
        {
            company._groups[side] = world.Create(new NewEntity { IsGroup = true, Rules = [new SharedAwareness(1) { Range = 20 }] });
            for (int count = 0; count < perSide; count++)
            {
                company.Add(side);
            }
            world.SetLeader(new SetLeader(company._groups[side], company._sides[side][0]));
        }
        return company;
    }

    public void Dispose() => _indexes.Dispose();

    public void Replenish()
    {
        World.Events.Deliver();
        foreach (EntityId who in _fallen)
        {
            for (int side = 0; side < 2; side++)
            {
                if (_sides[side].Remove(who))
                {
                    World.Remove(who);
                    Add(side);
                    Replaced++;
                    break;
                }
            }
        }
        _fallen.Clear();
        World.Land();
        if (++_turn % ChangeEverySteps != 0)
        {
            return;
        }
        for (int side = 0; side < 2; side++)
        {
            List<EntityId> mine = _sides[side];
            List<EntityId> theirs = _sides[1 - side];
            World.SetLeader(new SetLeader(_groups[side], mine[_random.Next(mine.Count)]));
            EntityId provoked = mine[_random.Next(mine.Count)];
            World.Request(_moods.Change, SceneParts.Taunt(provoked, theirs[_random.Next(theirs.Count)], _statuses));
        }
    }

    private void Add(int side)
    {
        Vector3 at = new((side == 0 ? -SideDistanceMeters : SideDistanceMeters) + ((_random.NextSingle() - 0.5f) * SideWidthMeters), 0, (_random.NextSingle() - 0.5f) * SideDepthMeters);
        EntityId who = World.Create(new NewEntity
        {
            States = [_life.WithFull(), .. side == 0 ? new[] { _red.AsValue() } : []],
            Body = new CylinderShape(0.4f, 1.8f),
            Place = new(at),
            Rules =
            [
                new Sight(15) { Near = 3 },
                _knows,
                new Brain([new KeepNear(8, 4), new UseAbilities()]) { ReactionSeconds = 0.2f, ReactionSpreadSeconds = 0.2f },
                new Home(new NavigationPlace(at)),
                SceneParts.AngerOf(_moods),
            ],
        });
        World.Attach(who, new Member(_groups[side]));
        if (_sides[side].Count > 0)
        {
            World.Attach(who, new Guard(_sides[side][0]));
        }
        _sides[side].Add(who);
    }
}
