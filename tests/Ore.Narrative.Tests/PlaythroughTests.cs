// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Numerics;
using System.Text.Json;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Quests;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Triggers;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Tests;

/// <summary>A small game that is played, saved at a waypoint, loaded and walked through again.</summary>
[TestClass]
public sealed class PlaythroughTests : IDisposable
{
    private const string Box = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [1, 1, 1], \"facing\": 0 } }";
    private const string Opens = "\"rules\": { \"mechanism\": { \"rule\": \"things:mechanism\", \"positions\": [\"closed\", \"open\"] } }";

    private static readonly Vector3 InHall = new(6, 0, 4);
    private static readonly Vector3 InField = new(50, 0, 4);

    private sealed class Hundred : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly RuleSchema _schema;
    private readonly RegionMap _map;
    private readonly Arrivals _arrivals;
    private readonly Levels _levels;
    private readonly EntityDefinitions _entities;
    private readonly GameAttributes _attributes;
    private readonly ItemModifiers _modifiers;
    private readonly Life _life;
    private readonly Mechanisms _mechanisms;
    private readonly Abilities _abilities;
    private readonly LevelTriggers _triggers;
    private readonly QuestLog _quests;
    private readonly FactNames _facts;
    private World _world = null!;
    private WorldRegions _regions = null!;
    private Journeys _journeys = null!;
    private EntityId _hero;

    public PlaythroughTests()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["pieces/hall.json"] = """[{ "id": "hall", "min": [0, 0, 0], "max": [16, 6, 8], "links": [{ "to": "field", "at": [16, 0, 4] }] }]""",
            ["pieces/field.json"] = """[{ "id": "field", "min": [16, 0, 0], "max": [60, 6, 8] }]""",
            ["pieces/shore.json"] = """[{ "id": "shore", "min": [100, 0, 0], "max": [116, 6, 8] }]""",
            ["arrivals/hall.json"] = """[{ "id": "hall_foot", "at": [6, 0, 4], "facing": 0 }]""",
            ["arrivals/shore.json"] = """[{ "id": "shore_foot", "at": [104, 0, 4], "facing": 0 }]""",
            ["levels/hall.json"] = $$"""
                [{ "id": "alpha", "what": "wolf", "at": [2, 0, 2] }, { "id": "beta", "what": "wolf", "at": [4, 0, 2] }, { "id": "barrel", "what": "barrel", "at": [8, 0, 2] },
                 { "id": "hall_chest", "what": "chest", "at": [10, 0, 2] }, { "id": "hall_door", {{Box}}, "at": [14, 0, 4], {{Opens}} }, { "id": "lever", {{Box}}, "at": [2, 0, 7], {{Opens}} },
                 { "id": "nest", {{Box}}, "at": [10, 0, 6], "rules": { "spawner": { "rule": "entities:spawner", "what": "wolf", "alive": 2, "inAll": 4 } } },
                 { "id": "snare", {{Box}}, "at": [12, 0, 2], "resetsOnLoad": true, {{Opens}} }, { "id": "cache", "what": "chest", "at": [12, 0, 4], "resetsOnLoad": true },
                 { "id": "scout", "what": "wolf", "at": [4, 0, 6], "resetsOnLoad": true },
                 { "id": "ambush", {{Box}}, "at": [12, 0, 6], "resetsOnLoad": true, "rules": { "spawner": { "rule": "entities:spawner", "what": "wolf", "inAll": 4, "startsOff": true } } }]
                """,
            ["levels/field.json"] = """[{ "id": "gamma", "what": "wolf", "at": [52, 0, 4] }, { "id": "field_chest", "what": "chest", "at": [48, 0, 4] }]""",
            ["levels/shore.json"] = $$"""
                [{ "id": "omega", "what": "wolf", "at": [106, 0, 4] }, { "id": "shore_chest", "what": "chest", "at": [108, 0, 4] }, { "id": "shore_door", {{Box}}, "at": [110, 0, 4], {{Opens}} }]
                """,
            ["entities/all.json"] = $$"""
                [{ "id": "party", "isGroup": true }, { "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human" }, { "id": "wolf", "body": { "radius": 0.4, "height": 1 }, "facts": { "temper": "wild" } },
                 { "id": "barrel", {{Box}} }, { "id": "chest", {{Box}}, "holds": [{ "item": "coin" }, { "item": "gem" }] }, { "id": "coin", "isItem": true }, { "id": "gem", "isItem": true },
                 { "id": "ring", "isItem": true, "takes": { "finger": 1 }, "marks": ["ring"] }, { "id": "potion", "isItem": true, "use": { "ability": "sip", "uses": 3 } }]
                """,
            ["equipment/all.json"] = """[{ "id": "human", "slots": { "finger": "finger" } }]""",
            ["attributes/all.json"] = """[{ "id": "strength", "is": 10 }]""",
            ["rarities/all.json"] = """[{ "id": "magic", "rank": 1 }]""",
            ["modifiers/all.json"] = """
                [{ "id": "of_the_bear", "slot": "suffix", "fits": [["ring"]], "family": "strength", "rolls": { "amount": { "least": 1, "most": 9, "whole": true } },
                   "gives": { "strength": { "rule": "attributes:change", "of": "strength", "add": "roll(amount)" } } }]
                """,
            ["abilities/all.json"] = """
                [{ "id": "sip", "targets": "self", "isImmediate": true, "do": [{ "gives": { "life": 20 }, "to": "user" }] },
                 { "id": "call", "targets": "self", "isImmediate": true, "leaves": { "create": "wolf", "seconds": 600 } }]
                """,
            ["facts/all.json"] = """
                [{ "id": "pulls", "type": "number" }, { "id": "nests_cleared", "type": "number" }, { "id": "met", "type": "flag", "of": "actor" },
                 { "id": "temper", "type": "choice", "of": "actor", "values": ["calm", "wild", "tame"], "resetsOnLoad": true }, { "id": "alarm", "type": "flag", "resetsOnLoad": true }, { "id": "alarms", "type": "number" }]
                """,
            ["triggers/all.json"] = """
                [{ "id": "opens_door", "on": [{ "signal": "lever" }], "times": 1, "sets": [{ "fact": "pulls", "add": 1 }], "do": [{ "command": "move", "thing": "hall_door", "position": "open" }] },
                 { "id": "ambushes", "on": [{ "signal": "snare" }], "times": 1, "resetsOnLoad": true, "do": [{ "command": "start_by", "thing": "ambush", "by": "activator" }] },
                 { "id": "counts_alarms", "when": "alarm", "sets": [{ "fact": "alarms", "add": 1 }] },
                 { "id": "nest_cleared", "on": [{ "cleared": "nest" }], "sets": [{ "fact": "nests_cleared", "add": 1 }] }]
                """,
            ["quests/all.json"] = """
                [{ "id": "wolves", "startsWhen": "pulls >= 1", "tasks": [{ "id": "open", "when": "pulls >= 1" }, { "id": "clear", "after": ["open"], "when": "nests_cleared >= 1" }],
                   "outcomes": [{ "id": "safe", "after": ["clear"] }] }]
                """,
        });
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddItems(new ItemOptions());
        rules.AddGroups(new GroupOptions());
        _life = rules.AddLife(new Hundred());
        rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 4,
                BlockedSeconds = 10,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [],
        });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        _map = setup.AddPieces();
        _arrivals = setup.AddArrivals(_map);
        _mechanisms = setup.AddMechanisms();
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is not null || made.Id == new DefinitionId("barrel") ? [_life!.WithFull()] : [] });
        setup.AddEquipment(_entities);
        _attributes = setup.AddAttributes();
        _modifiers = setup.AddModifiers();
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = orders,
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
            Amounts = new Dictionary<string, Amount> { ["life"] = _life },
            ChangeCreated = (world, user, made) => made with { Name = new("called"), Rules = [.. made.Rules, new Member(world.TryGetGroup(user, out EntityId group) ? group : default)] },
        });
        setup.AddSpawners(new SpawnerOptions { Entities = _entities, Life = _life });
        _levels = setup.AddLevels(_entities);
        _triggers = setup.AddTriggers(new TriggerOptions { Levels = _levels });
        _quests = setup.AddQuests();
        _facts = setup.Facts;
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        _schema = schema;
    }

    [TestMethod]
    public void WhatWasDoneBeforeASaveAtAWaypointIsDoneAfterIt()
    {
        UseWorld(new World(_schema, ticksPerSecond: 10, seed: 1));
        EntityId group = _world.Create(_entities.Make(new DefinitionId("party")));
        _hero = _world.Create(_entities.Make(new DefinitionId("hero"), new NavigationPlace(InHall)) with { Name = new("hero") });
        _world.Attach(_hero, new Member(group));
        _regions.AddSource(_hero);
        Run(5);
        MadeItem bear = new(1, new("magic"), [new PickedModifier(new("of_the_bear"), new Dictionary<string, float> { ["amount"] = 7 })]);
        Assert.IsTrue(_world.View.TryFindSlots(_hero, ["finger"], out SlotSet finger));
        _world.Create(_modifiers.Make(_entities, _entities.Find(new("ring"))!, bear) with { Item = new NewItem(_hero, finger) });
        EntityId potion = _world.Create(_entities.Make(new DefinitionId("potion")) with { Item = new NewItem(_hero) });
        Run(1);

        _world.Request(_life.SetLife, new SetLife(_hero, 40));
        Run(1);
        Assert.IsNull(_abilities.UseItem(_world, _hero, potion, new(_hero)));
        Assert.IsNull(_abilities.Use(_world, _hero, _abilities.Find(new("call"))!, new(_hero)));
        _world.Request(_life.Kill, new Kill(Find("alpha")));
        _world.Request(_life.SetLife, new SetLife(Find("beta"), 30));
        _world.Request(_life.Kill, new Kill(Find("barrel")));
        _world.Request(_mechanisms.Move, new MoveMechanism(Find("lever"), "open"));
        _world.Request(_triggers.Signals, new Signal(Find("lever"), _hero));
        TakeFrom("hall_chest", "coin");
        KillTheNest();
        Run(5);
        Go(InField);
        _world.Request(_life.Kill, new Kill(Find("gamma")));
        TakeFrom("field_chest", "coin");
        TakeFrom("field_chest", "gem");
        Go(InHall);
        // What the ability made would stay for good, since the end of its time is not kept.
        Assert.IsFalse(_world.View.TryFind(new("called"), out _));
        Assert.IsNull(_abilities.Use(_world, _hero, _abilities.Find(new("call"))!, new(_hero)));
        Run(2);
        const string Hero = "hero 60 holds [coin coin gem potion ring], strength 17, 2 sips";
        const string Quest = "Active: open Done, clear Open";
        Assert.AreEqual($"{Hero}; {Quest}", DescribeHero());
        Assert.IsFalse(_regions.IsLoaded("field"));

        Assert.IsTrue(_world.View.TryGetGroup(Find("called"), out _));
        Party party = Party.Of(_world.View, _hero);
        Assert.IsNull(WaypointSave.Check(_world, party));
        WaypointSave save = WaypointSave.FromJson(WaypointSave.Take(_world, _entities, party, new("hall_foot")).ToJson());
        UseWorld(save.World.CreateWorld(_schema));
        party = save.Party.CreateIn(_world, _entities);
        Assert.AreEqual(new DefinitionId("hero"), save.Party.Members[0].Name);
        _hero = party.Members[0];
        _journeys.Bring(party.Members, save.Arrival);
        _regions.AddSource(_hero);
        Run(20);

        Assert.IsFalse(_world.View.TryFind(new("called"), out _));
        Assert.AreEqual($"{Hero}; {Quest}", DescribeHero());
        Assert.AreEqual("alpha Dead, beta 100, barrel Dead, hall_chest [gem], hall_door open, lever open, nest 2 alive", DescribeAll("alpha", "beta", "barrel", "hall_chest", "hall_door", "lever", "nest"));
        Go(InField);
        Assert.AreEqual("gamma Dead, field_chest []", DescribeAll("gamma", "field_chest"));
        Assert.IsTrue(_journeys.TryBegin(_hero, new("shore_foot"), out _));
        Run(20);
        Assert.AreEqual("omega 100, shore_chest [coin gem], shore_door closed", DescribeAll("omega", "shore_chest", "shore_door"));

        Assert.IsTrue(_journeys.TryBegin(_hero, new("hall_foot"), out _));
        Run(20);
        _world.Request(_triggers.Signals, new Signal(Find("lever"), _hero));
        KillTheNest();
        Run(5);
        Assert.AreEqual("alpha Dead, beta 100, barrel Dead, hall_chest [gem], hall_door open, lever open, nest 0 alive", DescribeAll("alpha", "beta", "barrel", "hall_chest", "hall_door", "lever", "nest"));
        Assert.AreEqual($"{Hero}; Ended safe: open Done, clear Done", DescribeHero());
        Assert.AreEqual(1, _world.View.GetFact(_facts["pulls"]));
    }

    // One of the four of the ambush is dead and one has joined the party, so two are alive.
    [TestMethod]
    public void WhatResetsIsAsTheLevelHasItAfterALoadAndStaysAsItIsWithinTheWorld()
    {
        UseWorld(new World(_schema, ticksPerSecond: 10, seed: 1));
        EntityId group = _world.Create(_entities.Make(new DefinitionId("party")));
        _hero = _world.Create(_entities.Make(new DefinitionId("hero"), new NavigationPlace(InHall)) with { Name = new("hero") });
        _world.Attach(_hero, new Member(group));
        _regions.AddSource(_hero);
        Run(5);
        void SetOff() => _world.Request(_triggers.Signals, new Signal(Find("snare"), _hero));
        List<EntityId> FindAmbush()
        {
            List<EntityId> alive = [];
            Spawners.FindAlive(_world.View, Find("ambush"), alive);
            return alive;
        }

        SetOff();
        Run(10);
        _world.Request(_mechanisms.Move, new MoveMechanism(Find("snare"), "open"));
        _world.Request(_life.Kill, new Kill(Find("scout")));
        _world.Request(_life.Kill, new Kill(FindAmbush()[0]));
        TakeFrom("cache", "coin");
        Go(InField);
        Go(InHall);
        SetOff();
        Run(10);
        Assert.AreEqual("snare open, cache [gem], scout Dead, ambush 3 alive", DescribeAll("snare", "cache", "scout", "ambush"));
        _world.Attach(FindAmbush()[0], new Member(group));
        Run(1);

        Party party = Party.Of(_world.View, _hero);
        Assert.HasCount(2, party.Members);
        WaypointSave save = WaypointSave.FromJson(WaypointSave.Take(_world, _entities, party, new("hall_foot")).ToJson());
        UseWorld(save.World.CreateWorld(_schema));
        party = save.Party.CreateIn(_world, _entities);
        _hero = party.Members[0];
        _journeys.Bring(party.Members, save.Arrival);
        _regions.AddSource(_hero);
        Run(20);
        Assert.AreEqual("snare closed, cache [coin gem], scout 100, ambush 0 alive", DescribeAll("snare", "cache", "scout", "ambush"));

        SetOff();
        Run(10);
        Assert.HasCount(4, FindAmbush());
        Assert.DoesNotContain(party.Members[1], FindAmbush());
        Assert.IsTrue(_world.View.Exists(party.Members[1]));
    }

    // The wolves are wild by their definition, and calm is the default.
    [TestMethod]
    public void FactThatResetsIsAsNewAfterALoadAndAFullSaveKeepsIt()
    {
        UseWorld(new World(_schema, ticksPerSecond: 10, seed: 1));
        _hero = _world.Create(_entities.Make(new DefinitionId("hero"), new NavigationPlace(InField)) with { Name = new("hero") });
        _regions.AddSource(_hero);
        Run(5);
        Set("alarm", 1);
        Set("temper", 2, "hero");
        Set("met", 1, "hero");
        Set("temper", 0, "gamma");
        Set("met", 1, "gamma");
        Go(InHall);
        Set("temper", 2, "alpha");
        Run(1);
        Assert.IsFalse(_world.View.TryFind(new("gamma"), out _));

        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        ArrayBufferWriter<byte> whole = new();
        using (Utf8JsonWriter writer = new(whole))
        {
            snapshot.Write(writer);
        }
        WaypointSave save = WaypointSave.FromJson(WaypointSave.Take(_world, _entities, Party.Of(_world.View, _hero), new("hall_foot")).ToJson());

        UseWorld(World.Load(_schema, whole.WrittenSpan));
        _hero = Find("hero");
        Run(1);
        Assert.AreEqual("alarm 1, alarms 1, hero tame met, alpha tame", DescribeFacts("hero", "alpha"));
        Go(InField);
        Assert.AreEqual("alarm 1, alarms 1, gamma calm met", DescribeFacts("gamma"));

        UseWorld(save.World.CreateWorld(_schema));
        Party party = save.Party.CreateIn(_world, _entities);
        _hero = party.Members[0];
        _journeys.Bring(party.Members, save.Arrival);
        _regions.AddSource(_hero);
        Run(20);
        Assert.AreEqual("alarm 0, alarms 1, hero calm met, alpha wild", DescribeFacts("hero", "alpha"));
        Set("alarm", 1);
        Go(InField);
        Assert.AreEqual("alarm 1, alarms 2, gamma wild met", DescribeFacts("gamma"));
    }

    public void Dispose()
    {
        _journeys.Dispose();
        _regions.Dispose();
    }

    private void UseWorld(World world)
    {
        _journeys?.Dispose();
        _regions?.Dispose();
        _world = world;
        _world.ThrowsOnRuleError = true;
        _triggers.Begin(_world);
        QuestLog.Begin(_world);
        _regions = new WorldRegions(_world, _map, _levels, new RegionOptions
        {
            Awake = ReachShape.Round(12),
            Regions = new(ReachShape.Round(4), ReachShape.Round(6), KeptSeconds: 2, RecheckDistance: 0.5f),
            Away = static (_, _) => new DepartureDelay(1),
        });
        _journeys = new Journeys(_world, _regions, _arrivals, new JourneyOptions());
    }

    private void Run(int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            foreach (string region in _regions.WantedRegions.Concat(_regions.RegionsToBring).Where(region => !_regions.IsLoaded(region)).ToList())
            {
                _regions.MarkLoaded(region);
            }
            while (_regions.TryLetGo(static _ => false, out _))
            {
            }
            _regions.Update();
            _journeys.Update();
            _world.Step();
            _world.Events.Deliver();
        }
    }

    // Long enough for the region that they leave to be let go.
    private void Go(Vector3 to)
    {
        _world.PutBodies([new BodyPlacement(_hero, new NavigationPlace(to))]);
        Run(60);
    }

    private void KillTheNest()
    {
        List<EntityId> alive = [];
        Spawners.FindAlive(_world.View, Find("nest"), alive);
        Assert.HasCount(2, alive);
        foreach (EntityId wolf in alive)
        {
            _world.Request(_life.Kill, new Kill(wolf));
        }
    }

    private void TakeFrom(string chest, string item)
    {
        EntityId holder = Find(chest);
        _world.MoveItems(new MoveItems([new ItemMove(Held(holder).First(one => WhatIs(one) == item), holder, _hero)]));
        Run(1);
    }

    private EntityId Find(string name) => _world.View.TryFind(new(name), out EntityId found) ? found : throw new AssertFailedException($"There is no '{name}'.");

    private void Set(string fact, float value, string? of = null) => _world.SetFact(new SetFact(_facts[fact], value, of is null ? default : Find(of)));

    private string DescribeFacts(params string[] names)
    {
        WorldView view = _world.View;
        return $"alarm {view.GetFact(_facts["alarm"])}, alarms {view.GetFact(_facts["alarms"])}, " + string.Join(", ", names.Select(name =>
            $"{name} {_facts["temper"].Values![(int)view.GetFact(_facts["temper"], Find(name))]}{(view.GetFact(_facts["met"], Find(name)) == 1 ? " met" : "")}"));
    }

    private string WhatIs(EntityId item) => _entities.TryGet(_world.View, item, out EntityDefinition? definition) ? definition.Id.Value : "?";

    private List<EntityId> Held(EntityId holder)
    {
        List<EntityId> held = [];
        _world.View.FindHeld(holder, held);
        return held;
    }

    private string NamesOfHeld(EntityId holder) => $"[{string.Join(' ', Held(holder).Select(WhatIs).Order(StringComparer.Ordinal))}]";

    private string DescribeAll(params string[] names) => string.Join(", ", names.Select(name => $"{name} {DescribeThing(Find(name))}"));

    private string DescribeThing(EntityId thing)
    {
        WorldView view = _world.View;
        if (Spawners.TryGet(view, thing, out _))
        {
            List<EntityId> alive = [];
            Spawners.FindAlive(view, thing, alive);
            return $"{alive.Count} alive";
        }
        if (_mechanisms.TryGet(view, thing, out MechanismStatus status))
        {
            return $"{status.Position}";
        }
        if (WhatIs(thing) == "chest")
        {
            return NamesOfHeld(thing);
        }
        return _life.GetCondition(view, thing) == LifeCondition.Dead ? "Dead" : $"{view.Get(thing, _life)}";
    }

    private string DescribeHero()
    {
        WorldView view = _world.View;
        QuestView quest = Assert.ContainsSingle(_quests.GetViews(view));
        double sips = view.GetLeft(Held(_hero).First(item => WhatIs(item) == "potion"));
        return $"hero {view.Get(_hero, _life)} holds {NamesOfHeld(_hero)}, strength {_attributes.Get(view, _hero, _attributes[new("strength")])}, {sips} sips; "
            + $"{quest.State} {quest.Outcome?.Id}".Trim() + ": " + string.Join(", ", quest.Tasks.Select(static task => $"{task.Task.Id} {task.State}"));
    }
}
