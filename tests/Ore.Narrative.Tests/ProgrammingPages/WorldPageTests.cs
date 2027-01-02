// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.AI.Decisions;
using Ore.AI.Routines;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Exploration;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.TimeOfDay;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Tests.ProgrammingPages;

/// <summary>What docs/programming/world.md reads, asks for and saves.</summary>
[TestClass]
public sealed class WorldPageTests
{
    private readonly RuleSchema _schema;
    private readonly GameAttributes _attributes;
    private readonly Life _life;
    private readonly FactDefinition _tier;
    private readonly FactDefinition _beganIn;
    private readonly FactDefinition _beaten;
    private readonly FactDefinition _seed;
    private readonly EntityDefinitions _entities;
    private readonly RegionMap _map;
    private readonly Arrivals _arrivals;
    private readonly Levels _levels;
    private readonly ExploredRegions _explored;

    public WorldPageTests()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 40 }, { "id": "level", "is": "(owner.began_in > 0 ? owner.began_in : tier) > 1 ? 40 : 3" }]""",
            ["facts/all.json"] = """[{ "id": "tier", "type": "number", "default": 1 }, { "id": "began_in", "type": "number", "of": "actor" }]""",
            ["entities/all.json"] = """[{ "id": "person", "body": { "radius": 0.4, "height": 1.8 } }, { "id": "party", "isGroup": true }]""",
            ["pieces/yard.json"] = """[{ "id": "yard", "min": [0, 0, 0], "max": [16, 6, 8] }]""",
            ["arrivals/yard.json"] = """[{ "id": "gate", "at": [4, 0, 4], "facing": 1 }]""",
            ["levels/yard.json"] = """[{ "id": "bandit", "what": "person", "at": [12, 0, 4] }]""",
        });
        _attributes = setup.AddAttributes();
        _life = setup.Rules.AddLife(_attributes.AsValue<FullLife>("max_life", question => question.Of));
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Rules.AddGroups(new GroupOptions());
        _beaten = setup.Facts.Add(new FactDefinition(new DefinitionId("bandits_beaten"), FactType.Number));
        _seed = setup.Facts.Add(new FactDefinition(new DefinitionId("seed"), FactType.Number));
        _map = setup.AddPieces();
        _arrivals = setup.AddArrivals(_map);
        _explored = setup.AddExploration(_map, new ExplorationOptions
        {
            FindExplorers = (view, found) =>
            {
                if (view.TryFind(new DefinitionId("ana"), out EntityId hero))
                {
                    found.Add(hero);
                }
            },
        });
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        _levels = setup.AddLevels(_entities);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
        _tier = setup.Facts["tier"];
        _beganIn = setup.Facts["began_in"];
    }

    [TestMethod]
    public void TheScreenHearsOfANightThatWasSleptThrough()
    {
        GameSetup setup = new(new MemoryContentFiles());
        WorldClock clock;
        clock = setup.AddWorldClock(new ClockOptions
        {
            MinutesPerDay = 48,
            StartsAt = 8,
            Parts = [new("morning", 6), new("day", 10), new("evening", 19), new("night", 21)],
        });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out _));
        World world = new(schema, ticksPerSecond: 10, seed: 1);
        clock.Begin(world);
        List<string> lines = [];

        world.Events.Listen<ClockChanged>(told =>
        {
            if (told.Event is { How: ClockChange.Passed, From: var from, To: var to })
            {
                lines.Add($"From {from.Hour:0} on day {from.Day} to {to.Hour:0} on day {to.Day}");
            }
        });
        world.TryRequest(clock.Pass, new PassTime(world.Entity) { Until = 7 }, out _, out _);

        world.Events.Deliver();
        Assert.AreEqual("From 8 on day 1 to 7 on day 2", lines.Single());
    }

    [TestMethod]
    public void ASmithIsMadeWhereTheyBelongAtNight()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 40 }]""",
            ["entities/all.json"] = """
                [{ "id": "person", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "brain": { "rule": "ai:brain", "choices": [{ "choice": "ai:keep-near", "distance": 0.5, "speed": 2 }] } } }]
                """,
            ["pieces/yard.json"] = """[{ "id": "yard", "min": [0, 0, 0], "max": [16, 6, 8] }]""",
            ["levels/yard.json"] = """
                [{ "id": "smith", "what": "person", "at": [12, 0, 4], "rules": { "day": { "rule": "ai:routine", "entries": [{ "at": 7, "place": [12, 0, 4] }, { "at": 21, "place": [2, 0, 4] }] } } }]
                """,
        });
        setup.Rules.AddVolumes(new VolumeOptions());
        Life life = setup.Rules.AddLife(setup.AddAttributes().AsValue<FullLife>("max_life", question => question.Of));
        setup.Rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 3,
                BlockedSeconds = 6,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.2f,
                NearGoalSeconds = 1.5f,
            },
            AgentTypes = [],
        });
        Brains brains = setup.AddBrain(new BrainOptions
        {
            Life = life,
            Awareness = setup.Rules.AddAwareness(new AwarenessOptions { Life = life, CanNotice = static (_, _, _) => false }),
            Orders = setup.Rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }),
            IsHostile = static (_, _, _) => false,
            MakeAttack = static (view, _, target) => new MoveTo(new Walk(view.GetPlace(target), 2, 1)),
        });
        RegionMap map = setup.AddPieces();
        Levels levels = setup.AddLevels(setup.AddEntities(new EntityOptions { GetStates = made => [life.WithFull()] }), pieces: map);
        WorldClock clock = setup.AddWorldClock(new ClockOptions { StartsAt = 23 });

        GameRoutines routines = setup.AddRoutines(brains, new RoutineOptions
        {
            Clock = clock,
            Levels = levels,
            Regions = map,
            MayBeSeen = (view, point) => view.TryFind(new DefinitionId("ana"), out EntityId hero)
                && view.TryGetPlace(hero, out NavigationPlace own) && Vector3.Distance(own.Position, point) < 40,
        });

        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        World world = new(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        clock.Begin(world);
        WorldRegions regions = new(world, map, levels, new RegionOptions { Awake = ReachShape.Round(20), Regions = new(ReachShape.Round(4), ReachShape.Round(6), KeptSeconds: 2, RecheckDistance: 0.5f) });
        regions.SetSource("start", new Vector3(4, 0, 4));
        Run(world, regions, null, steps: 5);
        Assert.IsTrue(world.View.TryFind(new DefinitionId("smith"), out EntityId smith));
        Assert.AreEqual(new Vector3(2, 0, 4), world.View.GetPlace(smith).Position);
        Assert.AreEqual(1, world.View.GetFact(routines.InPlace, smith));
    }

    [TestMethod]
    public void AHurtHeroComesBackFromASaveAndTheBeatenBanditStaysBeaten()
    {
        World world = new(_schema, ticksPerSecond: 10, seed: 1);
        WorldRegions regions = Begin(world);
        regions.SetSource("start", new Vector3(4, 0, 4));
        Run(world, regions, null, steps: 3);
        EntityId group = world.Create(_entities.Make(new DefinitionId("party")));
        EntityId hero = world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(new(4, 0, 4))) with { Name = new("ana") });
        world.Attach(hero, new Member(group));
        (FactDefinition tier, FactDefinition beganIn) = (_tier, _beganIn);
        world.SetFact(new SetFact(beganIn, world.View.GetFact(tier), hero));
        Run(world, regions, null, steps: 2);
        (Life life, FactDefinition beaten, EntityDefinitions entities, RuleSchema schema) = (_life, _beaten, _entities, _schema);

        world.Events.Listen<Died>(told =>
        {
            if (told.Event.Source == hero)
            {
                world.SetFact(new SetFact(beaten, world.View.GetFact(beaten) + 1));
            }
        });

        world.View.TryFind(new DefinitionId("bandit"), out EntityId bandit);
        world.Request(life.Harm, new Harm(bandit, 100) { Source = hero });
        Run(world, regions, null, steps: 1);

        if (!world.TryRequest(life.Harm, new Harm(bandit, 5), out _, out Refusal? refusal))
        {
            Console.WriteLine(refusal.Reason);
        }
        Assert.IsNotNull(refusal);
        world.Request(life.Harm, new Harm(hero, 15));
        world.Step();

        world.Events.Deliver();
        Assert.IsTrue(world.TrySettle());
        Party party = Party.Of(world.View, hero);
        byte[] json = WaypointSave.Take(world, entities, party, arrival: new DefinitionId("gate")).ToJson();
        Assert.IsNull(WaypointSave.Check(world, party));

        WaypointSave save = WaypointSave.FromJson(json);
        world = save.World.CreateWorld(schema);
        regions = Begin(world);
        using Journeys journeys = new(world, regions, _arrivals, new JourneyOptions());
        party = save.Party.CreateIn(world, entities);
        journeys.Bring(party.Members, save.Arrival);
        regions.AddSource(party.Members[0]);

        Run(world, regions, journeys, steps: 20);

        Assert.IsFalse(journeys.IsTravelling);
        Assert.IsTrue(world.View.TryFind(new DefinitionId("ana"), out hero));
        Assert.AreEqual(25, world.View.Get(hero, life));
        Assert.AreEqual(1, world.View.GetFact(beaten));
        Assert.IsTrue(world.View.TryFind(new DefinitionId("bandit"), out bandit));
        Assert.IsTrue(world.View.IsDead(bandit));

        JourneyPlace opened = new(world.View.GetPlace(hero).Position, "yard");
        journeys.TryBegin(hero, opened, out Refusal? why);
        Assert.IsNull(why);

        world = new(schema, ticksPerSecond: 10, seed: 1);
        world.SetFact(new SetFact(tier, 2));
        party = save.Party.CreateIn(world, entities, isAnotherWorld: true);
        EntityId other = world.Create(_entities.Make(new DefinitionId("person")));
        world.Step();
        Assert.IsTrue(world.View.TryFind(new DefinitionId("ana"), out hero));
        Assert.AreEqual(hero, Assert.ContainsSingle(party.Members));
        AttributeDefinition level = _attributes[new("level")];
        Assert.AreEqual((3, 40), (_attributes.Get(world.View, hero, level), _attributes.Get(world.View, other, level)));
    }

    [TestMethod]
    public void AMapGetsWhatIsNew()
    {
        World world = new(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        ExploredRegions explored = _explored;
        explored.Begin(world);
        world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(new(4, 0, 4))) with { Name = new("ana") });
        List<byte> drawn = [];
        world.Events.Listen<AreaExplored>(told =>
        {
            (_, ExploredLayer layer, SquareArea squares) = told.Event;
            byte[] degrees = new byte[squares.Width * squares.Depth];
            explored.CopyDegrees(world.View, layer, squares, degrees);
            drawn.AddRange(degrees);
        });
        world.Step();
        world.Events.Deliver();

        Assert.Contains((byte)255, drawn);
    }

    [TestMethod]
    [DataRow(7, true)]
    [DataRow(8, false)]
    public void AGuestIsInTheYardInEverySecondGame(int drawn, bool isThere)
    {
        (FactDefinition seed, EntityDefinitions entities) = (_seed, _entities);
        World world = new(_schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        world.SetFact(new SetFact(seed, drawn));
        InterestSettings reach = new(ReachShape.Round(4), ReachShape.Round(6), KeptSeconds: 2, RecheckDistance: 0.5f);

        RegionOptions options = new()
        {
            Awake = ReachShape.Round(30),
            Regions = reach,
            AddedThings = (view, region) => region == "yard" && view.GetFact(seed) % 2 == 1
                ? [new PlacedThing(new("yard_guest"), new Vector3(6, 0, 4), new(entities.Find(new("person"))!), respawnChance: 0.2f)] : [],
        };

        WorldRegions regions = new(world, _map, _levels, options);
        regions.SetSource("start", new Vector3(4, 0, 4));
        Run(world, regions, null, steps: 4);

        Assert.AreEqual(isThere, world.View.TryFind(new DefinitionId("yard_guest"), out _));
    }

    private WorldRegions Begin(World world)
    {
        world.ThrowsOnRuleError = true;
        return new WorldRegions(world, _map, _levels, new RegionOptions
        {
            Awake = ReachShape.Round(20),
            Regions = new(ReachShape.Round(4), ReachShape.Round(6), KeptSeconds: 2, RecheckDistance: 0.5f),
        });
    }

    private static void Run(World world, WorldRegions regions, Journeys? journeys, int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            foreach (string region in regions.WantedRegions.Concat(regions.RegionsToBring).Where(region => !regions.IsLoaded(region)).ToList())
            {
                regions.MarkLoaded(region);
            }
            regions.Update();
            journeys?.Update();
            world.Step();
            world.Events.Deliver();
        }
    }
}
