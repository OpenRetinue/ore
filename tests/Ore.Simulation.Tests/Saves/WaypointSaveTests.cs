// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Defeats;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Saves;

/// <summary>A party of Ana and Ben, of whom a level places Ben, and a chest that they share.</summary>
[TestClass]
public sealed class WaypointSaveTests : IDisposable
{
    private readonly RuleSchema _schema;
    private readonly RegionMap _map;
    private readonly Arrivals _arrivals;
    private readonly Levels _levels;
    private readonly Life _life;
    private readonly GameAmounts _amounts;
    private readonly GroupDefeats _defeats;
    private readonly EntityDefinitions _entities;
    private readonly List<DefeatStage> _stages = [];
    private World _world = null!;
    private WorldRegions _regions = null!;
    private Journeys _journeys = null!;
    private Party _party;

    public WaypointSaveTests()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["pieces/west.json"] = """[{ "id": "hall", "min": [0, 0, 0], "max": [16, 6, 8] }]""",
            ["pieces/far.json"] = """[{ "id": "field", "min": [100, 0, 0], "max": [116, 6, 8] }]""",
            ["arrivals/west.json"] = """[{ "id": "hall_foot", "at": [4, 0, 4], "facing": 1 }]""",
            ["levels/west.json"] = """[{ "id": "ben", "what": "hero", "at": [2, 0, 2] }, { "id": "rat", "what": "hero", "at": [12, 0, 2] }, { "id": "relic", "what": "coin", "at": [5, 0, 5] }]""",
            ["amounts/all.json"] = """[{ "id": "gold", "most": 100, "starts": 0 }, { "id": "mana", "most": "max_life" }]""",
            ["attributes/all.json"] = """[{ "id": "strength", "is": 10 }, { "id": "max_life", "is": 40 }]""",
            ["equipment/all.json"] = """[{ "id": "human", "slots": { "finger": "finger", "waist": "waist", "head": "head" } }]""",
            ["entities/all.json"] = """
                [{ "id": "party", "isGroup": true, "amounts": ["gold"], "rules": { "defeat": { "rule": "groups:defeat", "seconds": 3 } } },
                 { "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "amounts": ["mana"],
                   "rules": { "sure": { "rule": "attributes:change", "of": "strength", "add": 1, "while": "strength >= 10" } } }, { "id": "stash" },
                 { "id": "ring", "isItem": true, "takes": { "finger": 1 }, "rules": { "tough": { "rule": "attributes:change", "of": "max_life", "add": 10 } } }, { "id": "coin", "isItem": true },
                 { "id": "band", "isItem": true, "takes": { "finger": 1 }, "rules": { "strong": { "rule": "attributes:change", "of": "strength", "add": 5 } } },
                 { "id": "crown", "isItem": true, "takes": { "head": 1 }, "rules": { "heavy": { "rule": "attributes:change", "of": "max_life", "add": -5 } } },
                 { "id": "belt", "isItem": true, "takes": { "waist": 1 }, "needs": [{ "if": "strength >= 16", "reason": "weak" }], "rules": { "tough": { "rule": "attributes:change", "of": "max_life", "add": 20 } } }]
                """,
        });
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Rules.AddItems(new ItemOptions());
        GameAttributes attributes = setup.AddAttributes();
        _life = setup.Rules.AddLife(attributes.AsValue<FullLife>("max_life", static question => question.Of), static (_, _) => new LifeSettings { CanGoDown = true });
        setup.Rules.AddGroups(new GroupOptions());
        _defeats = setup.AddDefeats(_life);
        _amounts = setup.AddAmounts();
        _map = setup.AddPieces();
        _arrivals = setup.AddArrivals(_map);
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        setup.AddEquipment(_entities);
        _levels = setup.AddLevels(_entities);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        _schema = schema;
        UseWorld(NewWorld());
        _regions.SetSource("start", new Vector3(4, 0, 4));
        Run(3);
        EntityId group = _world.Create(_entities.Make(new DefinitionId("party")));
        EntityId ana = _world.Create(_entities.Make(new DefinitionId("hero"), new NavigationPlace(new(6, 0, 4))) with { Name = new("ana") });
        EntityId chest = _world.Create(_entities.Make(new DefinitionId("stash")) with { Name = new("stash") });
        _world.Create(_entities.Make(new DefinitionId("coin")) with { Item = new NewItem(chest) });
        _world.Attach(ana, new Member(group));
        _world.Attach(Find("ben"), new Member(group));
        Run(2);
        _party = Party.Of(_world.View, ana) with { Things = [chest] };
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ThePartyArrivesAsItWasInItsOwnWorldAndInAFreshOne(bool isFresh)
    {
        EntityId ben = Find("ben");
        _world.Create(_entities.Make(new DefinitionId("ring")) with { Item = new NewItem(ben, _world.View.TryFindSlots(ben, ["finger"], out SlotSet finger) ? finger : default) });
        Run(1);
        _world.Request(_life.SetLife, new SetLife(ben, 25));
        _world.Request(_life.Harm, new Harm(Find("ana"), 43));
        _world.Request(_life.Kill, new Kill(Find("rat")));
        _world.ChangeAmount(new ChangeAmount(_party.Group, _amounts[new("gold")], 7));
        _world.SetLeader(new SetLeader(_party.Group, ben));
        Run(2);
        string before = Describe();
        Assert.StartsWith("ana Down ", before);
        Assert.EndsWith("; ben Up 25 of 50 ring; coin; 7 gold, ben leads, Standing", before);
        Assert.IsNull(WaypointSave.Check(_world, _party));

        WaypointSave save = WaypointSave.FromJson(WaypointSave.Take(_world, _entities, _party, new("hall_foot")).ToJson());
        Assert.AreEqual(before, Describe());
        _stages.Clear();
        UseWorld(isFresh ? NewWorld() : save.World.CreateWorld(_schema));
        Bring(save);
        Run(1);
        Assert.AreEqual(new DefinitionId("regions:travelling"), WaypointSave.Check(_world, _party)?.Kind);
        Run(10);

        Assert.IsFalse(_journeys.IsTravelling);
        Assert.AreEqual(before, Describe());
        Assert.IsEmpty(_stages);
        Assert.AreEqual(_party.Members[1], Find("ben"));
        foreach (EntityId member in _party.Members)
        {
            Assert.IsLessThanOrEqualTo(4, Vector3.Distance(new(4, 0, 4), _world.View.GetPlace(member).Position));
        }
        Assert.AreEqual(isFresh ? LifeCondition.Up : LifeCondition.Dead, _life.GetCondition(_world.View, Find("rat")));
        Assert.AreEqual(save.Party.ToJson().Length, PartyRecord.Take(_world, _entities, _party).ToJson().Length);
    }

    [TestMethod]
    [DataRow("band", false, 52)]
    [DataRow("ring", false, 45)]
    [DataRow("band", true, 52)]
    [DataRow("ring", true, 45)]
    public void AmountsAreCutOnceAllThatIsWornCounts(string onFinger, bool isDead, double left)
    {
        Amount mana = _amounts[new("mana")];
        EntityId ben = Find("ben");
        Wear("crown", "head");
        Wear("belt", "waist");
        Wear("band", "finger");
        Run(1);
        _world.Request(_life.SetLife, new SetLife(ben, 52));
        _world.ChangeAmount(new ChangeAmount(ben, mana, 100));
        _world.ChangeAmount(new ChangeAmount(ben, mana, -3));
        if (isDead)
        {
            _world.Request(_life.Kill, new Kill(ben));
        }
        Run(1);
        string json = Encoding.UTF8.GetString(WaypointSave.Take(_world, _entities, _party, new("hall_foot")).ToJson());

        UseWorld(NewWorld());
        Bring(WaypointSave.FromJson(Encoding.UTF8.GetBytes(json.Replace("\"band\"", $"\"{onFinger}\"", StringComparison.Ordinal))));
        int told = 0;
        using IDisposable listener = _world.Events.Listen<AmountChanged>(_ => told++);
        Run(1);
        ben = Find("ben");
        if (!isDead)
        {
            Assert.AreEqual((left, left), (_world.View.Get(ben, _life), _world.View.Get(ben, mana)));
        }
        Run(9);
        Assert.AreEqual(0, told);
        if (isDead)
        {
            _world.Request(_life.Revive, new Revive(ben, 10));
            Run(1);
        }

        Assert.AreEqual((isDead ? 10 : left, left), (_world.View.Get(ben, _life), _world.View.Get(ben, mana)));

        void Wear(string what, string slot) =>
            _world.Create(_entities.Make(new DefinitionId(what)) with { Item = new NewItem(ben, _world.View.TryFindSlots(ben, [slot], out SlotSet slots) ? slots : default) });
    }

    [TestMethod]
    public void WhoeverOfThePartyIsLeftBehindInAFreshWorldStaysThere()
    {
        WaypointSave save = WaypointSave.Take(_world, _entities, _party, new("hall_foot"));
        UseWorld(NewWorld());
        Bring(save);
        Run(10);

        RegionRecords kept = _regions.TakeRecords([_party.Members[0]]);

        Assert.AreEqual(_world.View.GetPlace(Find("ben")).Position, Assert.ContainsSingle(kept.Left).At);
    }

    [TestMethod]
    public void EachWorldPlacesItsOwnItemAndItStaysTakenThere()
    {
        EntityId bag = _world.Create(_entities.Make(new DefinitionId("ring")) with { Name = new("bag"), Item = new NewItem(_party.Things[0]) });
        Run(1);
        Take(bag);
        WaypointSave home = WaypointSave.Take(_world, _entities, _party, new("hall_foot"));

        UseWorld(home.World.CreateWorld(_schema));
        Bring(home);
        Run(10);
        Assert.IsTrue(_world.View.TryGetHolder(Find("relic"), out EntityId holder));
        Assert.AreEqual(Find("bag"), holder);

        UseWorld(NewWorld());
        Bring(home, isAnotherWorld: true);
        Run(10);
        Assert.IsFalse(_world.View.TryGetHolder(Find("relic"), out _));
        Assert.AreEqual("coin", InBags());
        Take(Find("ana"));
        WaypointSave away = WaypointSave.Take(_world, _entities, _party, new("hall_foot"));

        foreach (WorldRecord left in (WorldRecord[])[home.World, away.World])
        {
            UseWorld(left.CreateWorld(_schema));
            Bring(away, isAnotherWorld: true);
            Run(10);
            Assert.IsFalse(_world.View.TryFind(new("relic"), out _));
            Assert.StartsWith("ana Up 40 of 40 coin;", Describe());
            Assert.AreEqual("coin", InBags());
        }

        void Take(EntityId into)
        {
            _world.MoveItems(new MoveItems([new ItemMove(Find("relic"), default, into)]));
            Run(1);
        }

        string InBags()
        {
            List<EntityId> held = [];
            _world.View.FindHeld(_party.Things[0], held);
            return string.Concat(held.Select(Held));
        }
    }

    [TestMethod]
    public void AFallGoesOnWhereItWasAndADefeatStays()
    {
        foreach (EntityId member in _party.Members)
        {
            _world.Request(_life.Kill, new Kill(member));
        }
        Run(22);
        Assert.AreEqual(DefeatStage.Falling, _defeats.GetStage(_world.View, _party.Group));

        Load();
        Assert.AreEqual(DefeatStage.Falling, _defeats.GetStage(_world.View, _party.Group));
        Run(12);
        Assert.AreEqual(DefeatStage.Defeated, _defeats.GetStage(_world.View, _party.Group));

        Load();
        Run(40);
        Assert.AreEqual(DefeatStage.Defeated, _defeats.GetStage(_world.View, _party.Group));

        void Load()
        {
            WaypointSave save = WaypointSave.Take(_world, _entities, _party, new("hall_foot"));
            UseWorld(save.World.CreateWorld(_schema));
            Bring(save);
            Run(6);
        }
    }

    [TestMethod]
    public void NothingOfAPartyIsThereIfTheContentLacksAPartOfItOrANameIsTaken()
    {
        string json = Encoding.UTF8.GetString(PartyRecord.Take(_world, _entities, _party).ToJson());

        Assert.Contains("'ana'", Assert.ThrowsExactly<InvalidOperationException>(() => PartyRecord.FromJson(Encoding.UTF8.GetBytes(json)).CreateIn(_world, _entities)).Message);
        UseWorld(NewWorld());
        PartyRecord lacking = PartyRecord.FromJson(Encoding.UTF8.GetBytes(json.Replace("\"coin\"", "\"florin\"", StringComparison.Ordinal)));
        Assert.Contains("florin", Assert.ThrowsExactly<InvalidDataException>(() => lacking.CreateIn(_world, _entities)).Message);
        Run(1);

        Assert.IsFalse(_world.View.TryFind(new("ana"), out _));
    }

    public void Dispose()
    {
        _journeys.Dispose();
        _regions.Dispose();
    }

    private World NewWorld() => new(_schema, ticksPerSecond: 10, seed: 1);

    private void UseWorld(World world)
    {
        _journeys?.Dispose();
        _regions?.Dispose();
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.Events.Listen<DefeatChanged>(happened => _stages.Add(happened.Event.Now));
        _regions = new WorldRegions(_world, _map, _levels, new RegionOptions { Awake = ReachShape.Round(12), Regions = new(ReachShape.Round(4), ReachShape.Round(6), KeptSeconds: 2, RecheckDistance: 0.5f) });
        _journeys = new Journeys(_world, _regions, _arrivals, new JourneyOptions());
    }

    private void Bring(WaypointSave save, bool isAnotherWorld = false)
    {
        _party = save.Party.CreateIn(_world, _entities, isAnotherWorld);
        _journeys.Bring(_party.Members, save.Arrival);
        _regions.AddSource(_party.Members[0]);
    }

    private void Run(int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            foreach (string region in _regions.WantedRegions.Where(region => !_regions.IsLoaded(region)).ToList())
            {
                _regions.MarkLoaded(region);
            }
            _regions.Update();
            _journeys.Update();
            _world.Step();
            _world.Events.Deliver();
        }
    }

    private EntityId Find(string name) => _world.View.TryFind(new(name), out EntityId found) ? found : throw new AssertFailedException($"There is no '{name}'.");

    private string Describe()
    {
        WorldView view = _world.View;
        IEnumerable<string> members = _party.Members.Select(who =>
            $"{NameOf(who)} {_life.GetCondition(view, who)} {view.Get(who, _life)} of {view.GetMaximum(who, _life)} {Held(who)}".TrimEnd());
        return $"{string.Join("; ", members)}; {Held(_party.Things[0])}; {view.Get(_party.Group, _amounts[new("gold")])} gold, {NameOf(view.GetLeader(_party.Group))} leads, {_defeats.GetStage(view, _party.Group)}";

        string NameOf(EntityId who) => view.TryGetName(who, out DefinitionId name) ? name.Value : "nobody";
    }

    private string Held(EntityId who)
    {
        List<EntityId> held = [];
        _world.View.FindHeld(who, held);
        return string.Join(' ', held.Select(item => _entities.TryGet(_world.View, item, out EntityDefinition? definition) ? definition.Id.Value : "?"));
    }
}
