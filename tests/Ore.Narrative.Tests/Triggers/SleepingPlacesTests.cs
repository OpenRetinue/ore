// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Scenes;
using Ore.Narrative.Tests.Scenes;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Triggers;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Tests.Triggers;

/// <summary>Triggers on a room in which everybody sleeps while nobody is near.</summary>
[TestClass]
public sealed class SleepingPlacesTests : IDisposable
{
    private static readonly Vector3 InTheRoom = new(20, 0, 4);
    private static readonly Vector3 FarAway = new(90, 0, 4);

    private const string TellsEmpty = """{ "id": "is_empty", "on": [{ "empty": "room" }], "do": [{ "command": "say", "text": "empty" }] }""";

    private readonly record struct Said(EntityId World, string Text, EntityId Who);

    private sealed record Refused : RuleParameters;

    private sealed class RefusedRule : Rule<Refused>
    {
        protected override Refusal? Check(Refused parameters, EntityId owner, WorldView world) => new("no");
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private readonly List<string> _told = [];
    private FactDefinition _ready = null!;
    private Life _life = null!;
    private EntityDefinitions _entities = null!;
    private Arrivals _arrivals = null!;
    private World _world = null!;
    private WorldRegions _regions = null!;
    private RuleSchema _schema = null!;
    private RegionMap _map = null!;
    private Levels _levels = null!;
    private LevelTriggers _triggers = null!;

    [TestMethod]
    [DataRow(1, 20f, DisplayName = "one wakes in a step, and the room first")]
    [DataRow(4, 4f, DisplayName = "they sleep on, since they are too far away")]
    public void WhoSleepsInARoomIsStillInIt(int mostWoken, float awake)
    {
        Start("""
            { "id": "is_empty", "on": [{ "empty": "room" }], "do": [{ "command": "say", "text": "empty" }] },
            { "id": "is_entered", "on": [{ "entered": "room" }], "do": [{ "command": "say", "text": "entered" }] }
            """, new RegionOptions { Awake = ReachShape.Round(awake), MostWokenInAStep = mostWoken, Regions = Reach() });
        foreach (float x in (float[])[10, 30, 20])
        {
            _regions.SetSource("party", new Vector3(x, 0, 4));
            Run(8);
        }
        Assert.DoesNotContain("empty", _told);
        _told.Clear();
        _regions.SetSource("party", new Vector3(10, 0, 4));
        Run(8);

        _regions.SetSource("party", FarAway);
        Run(10);
        _regions.SetSource("party", InTheRoom);
        Run(20);

        Assert.AreSequenceEqual([], _told);
    }

    [TestMethod]
    [DataRow(1, 20f, 0)]
    [DataRow(1, 20f, 3)]
    [DataRow(4, 4f, 0)]
    [DataRow(4, 4f, 3)]
    [DataRow(4, 200f, 0, DisplayName = "all are awake, in one step")]
    [DataRow(4, 200f, 3, DisplayName = "all are awake")]
    public void ARoomThatIsSwitchedOffAndOnIsNotEmpty(int mostWoken, float awake, int stepsOff)
    {
        Start(TellsEmpty, new RegionOptions { Awake = ReachShape.Round(awake), MostWokenInAStep = mostWoken, Regions = Reach() });
        _regions.SetSource("party", InTheRoom);
        Run(8);
        _regions.SetSource("party", FarAway);
        Run(10);
        EntityId room = Find("room");
        Assert.AreEqual(awake < 200, _world.View.IsAway(room));

        _world.ChangeVolume(new ChangeVolume(room) { IsOff = true });
        Run(stepsOff);
        _world.ChangeVolume(new ChangeVolume(room) { IsOff = false });
        Run(10);
        TellInside(room);
        _regions.SetSource("party", InTheRoom);
        Run(20);

        Assert.AreSequenceEqual(["5 inside"], _told);
    }

    [TestMethod]
    public void ARoomThatIsSwitchedOffAndOnAsItFallsAsleepIsNotEmpty()
    {
        Start(TellsEmpty, new RegionOptions { Awake = ReachShape.Round(20), Regions = Reach() });
        _regions.SetSource("party", InTheRoom);
        Run(8);
        EntityId room = Find("room");
        _regions.SetSource("party", FarAway);
        _world.ChangeVolume(new ChangeVolume(room) { IsOff = true });
        _world.ChangeVolume(new ChangeVolume(room) { IsOff = false });
        Run(1);
        Assert.IsTrue(_world.View.IsAway(room));

        TellInside(room);
        Run(10);

        Assert.AreSequenceEqual(["5 inside"], _told);
    }

    [TestMethod]
    [DataRow(4f, DisplayName = "all sleep")]
    [DataRow(200f, DisplayName = "all are awake")]
    public void ARoomThatBeginsOffIsEmptyOnlyOnceItIsOnAndAllAreDead(float awake)
    {
        Start(TellsEmpty, new RegionOptions
        {
            Awake = ReachShape.Round(awake),
            Regions = Reach(),
            Making = static (_, thing, made) => thing.Id == new DefinitionId("room") ? made with { Volume = made.Volume!.Value with { IsOff = true } } : made,
        });
        _regions.SetSource("party", FarAway);
        // So that the room is there when the trigger begins.
        _regions.Update();
        Run(20);
        EntityId room = Find("room");
        Assert.AreEqual(awake < 200, _world.View.IsAway(room));
        TellInside(room);

        _world.ChangeVolume(new ChangeVolume(room) { IsOff = false });
        Run(10);
        TellInside(room);
        Assert.AreSequenceEqual(["0 inside", "5 inside"], _told);

        _regions.SetSource("party", InTheRoom);
        Run(20);
        for (int wolf = 1; wolf <= 5; wolf++)
        {
            _world.Request(_life.Kill, new Kill(Find($"wolf_{wolf}")));
        }
        Run(10);
        Assert.AreSequenceEqual(["0 inside", "5 inside", "empty"], _told);

        _world.ChangeVolume(new ChangeVolume(room) { IsOff = true });
        Run(10);
        Assert.HasCount(3, _told);
        _world.ChangeVolume(new ChangeVolume(room) { IsOff = false });
        Run(10);
        Assert.AreSequenceEqual(["0 inside", "5 inside", "empty", "empty"], _told);
    }

    [TestMethod]
    [DataRow(1, 3, DisplayName = "the room is due first")]
    [DataRow(3, 1, DisplayName = "the wolves are due first")]
    [DataRow(double.PositiveInfinity, 1, DisplayName = "the room would sleep for good")]
    public void ARoomThatIsRemovedAndMadeAgainIsEmptyOnlyOnceAllInItAreDead(double roomSeconds, double wolfSeconds)
    {
        Start(TellsEmpty, new RegionOptions
        {
            Awake = ReachShape.Round(20),
            Regions = Reach(),
            MostMadeInAStep = 1,
            MostRemovedInAStep = 1,
            Away = (view, who) => new DepartureDelay(view.IsVolume(who) ? roomSeconds : wolfSeconds),
        });
        for (int visit = 0; visit < 2; visit++)
        {
            _regions.SetSource("party", InTheRoom);
            Run(20);
            _regions.SetSource("party", FarAway);
            Run(50);
            Assert.IsFalse(_world.View.TryFind(new("wolf_1"), out _));
        }
        _regions.SetSource("party", InTheRoom);
        Run(20);
        TellInside(Find("room"));
        Assert.AreSequenceEqual(["5 inside"], _told);

        for (int wolf = 1; wolf <= 5; wolf++)
        {
            _world.Request(_life.Kill, new Kill(Find($"wolf_{wolf}")));
        }
        Run(5);
        Assert.AreSequenceEqual(["5 inside", "empty"], _told);
        _regions.SetSource("party", FarAway);
        Run(50);
        _regions.SetSource("party", InTheRoom);
        Run(20);

        Assert.AreSequenceEqual(["5 inside", "empty"], _told);
    }

    [TestMethod]
    [DataRow(16)]
    [DataRow(1, DisplayName = "fewer are made in a step than sleep in the room")]
    public void ARoomIsMadeWithAllWhoSleepInItAlsoIfTheyWouldBeRemovedAtOnce(int mostMade)
    {
        Start(TellsEmpty, new RegionOptions { Awake = ReachShape.Round(5), Regions = Reach(), MostMadeInAStep = mostMade, Away = static (_, _) => new DepartureDelay(0) });
        _regions.SetSource("party", FarAway);
        Run(30);
        Assert.IsFalse(_world.View.TryFind(new("room"), out _));
        Assert.IsFalse(_world.View.TryFind(new("wolf_1"), out _));

        // Near the middle of the room, and too far from everybody in it.
        _regions.SetSource("party", InTheRoom);
        Run(20);

        TellInside(Find("room"));
        Assert.AreSequenceEqual(["5 inside"], _told);
    }

    [TestMethod]
    public void ARoomIsMadeAfterWhoeverWasLeftInIt()
    {
        Start(TellsEmpty.Replace("room", "cell", StringComparison.Ordinal), new RegionOptions { Awake = ReachShape.Round(5), Regions = Reach(), MostMadeInAStep = 1, Away = static (_, _) => new DepartureDelay(0) });
        _regions.SetSource("party", FarAway);
        _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(new(61.5f, 0, 4))) with { Name = new("visitor") });
        Run(30);
        Assert.IsFalse(_world.View.TryFind(new("cell"), out _));
        Assert.IsFalse(_world.View.TryFind(new("visitor"), out _));

        // Near the cell, and too far from the visitor.
        _regions.SetSource("party", new Vector3(56, 0, 4));
        Run(10);

        TellInside(Find("cell"));
        Assert.AreSequenceEqual(["1 inside"], _told);
    }

    [TestMethod]
    public void ARoomThatIsMadeWithNobodyInItIsEmptyOnceAndAgainOnlyIfTheGameMakesItAnew()
    {
        Start(TellsEmpty.Replace("room", "cell", StringComparison.Ordinal), new RegionOptions { Awake = ReachShape.Round(20), Regions = Reach(), Away = static (_, _) => new DepartureDelay(1) });
        Vector3 nearTheCell = new(60, 0, 4);
        for (int visit = 0; visit < 2; visit++)
        {
            _regions.SetSource("party", nearTheCell);
            Run(20);
            Assert.AreSequenceEqual(["empty"], _told);
            _regions.SetSource("party", FarAway);
            Run(30);
            Assert.IsFalse(_world.View.TryFind(new("cell"), out _));
        }
        _regions.SetSource("party", nearTheCell);
        Run(20);
        EntityId cell = Find("cell");
        Volume volume = _world.View.GetVolume(cell);
        _world.Remove(cell);
        Run(2);
        _world.Create(new NewEntity { Name = new("cell"), Volume = volume });
        Run(2);

        Assert.AreSequenceEqual(["empty", "empty"], _told);
    }

    [TestMethod]
    [DataRow("den", 20f, DisplayName = "the room around the nest")]
    [DataRow("hole", 20f, DisplayName = "the nest itself")]
    [DataRow("den", 4f, DisplayName = "the nest sleeps on as the room wakes")]
    public void ARoomIsNotEmptyWhileANestInItHasItsOwnToMakeAgain(string room, float awake)
    {
        Start(TellsEmpty.Replace("room", room, StringComparison.Ordinal) + """, { "id": "comes", "on": [{ "spawned": "hole" }], "do": [{ "command": "say", "text": "came" }] }""", new RegionOptions { Awake = ReachShape.Round(awake), Regions = Reach(), Away = static (_, _) => new DepartureDelay(1) }, """
            , { "id": "den", "volume": { "shape": { "kind": "box", "size": [16, 4, 8], "facing": 0 } }, "at": [80, 0, 4] },
              { "id": "hole", "volume": { "shape": { "kind": "box", "size": [3, 1, 3], "facing": 0 } }, "at": [85, 0, 4], "rules": { "spawner": { "rule": "entities:spawner", "what": "wolf", "inAll": 2 } } }
            """);
        Vector3 atTheHole = new(82.5f, 0, 4);
        _regions.SetSource("party", atTheHole);
        Run(10);
        Assert.HasCount(2, _told.Where(static told => told == "came"));
        // A place that is made for the first time is empty until the nest has made somebody.
        _told.Clear();
        for (int visit = 0; visit < 2; visit++)
        {
            _regions.SetSource("party", new Vector3(20, 0, 4));
            Run(30);
            Assert.IsEmpty(Wolves());
            _regions.SetSource("party", new Vector3(77, 0, 4));
            Run(10);
            _regions.SetSource("party", atTheHole);
            Run(10);
            Assert.HasCount(2, Wolves());
            Assert.AreSequenceEqual([], _told);
        }

        foreach (EntityId wolf in Wolves())
        {
            _world.Request(_life.Kill, new Kill(wolf));
        }
        Run(5);
        Assert.AreSequenceEqual(["empty"], _told);
        Assert.IsEmpty(Wolves());

        List<EntityId> Wolves()
        {
            List<EntityId> found = [];
            Spawners.FindAlive(_world.View, Find("hole"), found);
            return found;
        }
    }

    [TestMethod]
    public void ANestIsNotEmptyWhileSomebodyWhoIsPlacedInItIsRemoved()
    {
        Start(TellsEmpty.Replace("room", "hole", StringComparison.Ordinal), new RegionOptions { Awake = ReachShape.Round(20), Regions = Reach(), Away = static (_, _) => new DepartureDelay(1) }, """
            , { "id": "guest", "what": "wolf", "at": [85, 0, 4] },
              { "id": "hole", "volume": { "shape": { "kind": "box", "size": [3, 1, 3], "facing": 0 } }, "at": [85, 0, 4], "rules": { "spawner": { "rule": "entities:spawner", "what": "wolf", "inAll": 2, "startsOff": true } } }
            """);
        Vector3 atTheHole = new(82.5f, 0, 4);
        _regions.SetSource("party", atTheHole);
        Run(10);
        _regions.SetSource("party", new Vector3(20, 0, 4));
        Run(30);
        Assert.IsFalse(_world.View.TryFind(new("guest"), out _));
        _regions.SetSource("party", atTheHole);
        Run(10);
        Assert.AreSequenceEqual([], _told);

        _world.Request(_life.Kill, new Kill(Find("guest")));
        Run(5);
        Assert.AreSequenceEqual(["empty"], _told);
    }

    [TestMethod]
    public void ARoomIsEmptyWithTheDeathOfItsLastAlsoWhileACorpseInItIsRemoved()
    {
        Start(TellsEmpty, new RegionOptions { Awake = ReachShape.Round(12), Regions = Reach(), Away = static (_, _) => new DepartureDelay(1) });
        _regions.SetSource("party", new Vector3(20, 0, 4));
        Run(10);
        foreach (string wolf in (string[])["wolf_1", "wolf_2", "wolf_3", "wolf_4"])
        {
            _world.Request(_life.Kill, new Kill(Find(wolf)));
        }
        Run(5);
        _regions.SetSource("party", new Vector3(37, 0, 4));
        Run(30);
        Assert.IsFalse(_world.View.TryFind(new("wolf_1"), out _));
        Assert.IsFalse(_world.View.IsAway(Find("room")));
        Assert.AreSequenceEqual([], _told);

        _world.Request(_life.Kill, new Kill(Find("wolf_5")));
        Run(1);
        Assert.AreSequenceEqual(["empty"], _told);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "their mother dies")]
    [DataRow(false, DisplayName = "their mother is taken away")]
    public void ARoomIsEmptyOnceWhoWasToReturnToItNeverWill(bool dies)
    {
        Start(TellsEmpty.Replace("room", "den", StringComparison.Ordinal), new RegionOptions { Awake = ReachShape.Round(4), Regions = Reach(), Away = static (_, _) => new DepartureDelay(1) }, """
            , { "id": "den", "volume": { "shape": { "kind": "box", "size": [16, 4, 8], "facing": 0 } }, "at": [80, 0, 4] },
              { "id": "mother", "what": "wolf", "at": [85, 0, 4], "rules": { "spawner": { "rule": "entities:spawner", "what": "wolf", "inAll": 2, "childrenDie": true } } }
            """);
        _regions.SetSource("party", new Vector3(82.5f, 0, 4));
        Run(10);
        _told.Clear();
        _regions.SetSource("party", new Vector3(20, 0, 4));
        Run(30);
        // The room wakes, and the mother sleeps on.
        _regions.SetSource("party", new Vector3(77, 0, 4));
        Run(10);
        Assert.IsTrue(Spawners.AreAnyToReturn(_world.View, Find("den")));
        Assert.AreSequenceEqual([], _told);

        if (dies)
        {
            // It hears of its death when it wakes.
            _world.Request(_life.Kill, new Kill(Find("mother")));
            _regions.SetSource("party", new Vector3(82.5f, 0, 4));
        }
        else
        {
            _world.Remove(Find("mother"));
        }
        Run(10);
        Assert.AreSequenceEqual(["empty"], _told);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(", \"who\": \"party\"")]
    public void ARoomIsNotEmptyWhileThePartyIsStillToArriveInIt(string who)
    {
        Start(TellsEmpty.Replace("\"room\"", $"\"cell\"{who}", StringComparison.Ordinal), new RegionOptions { Awake = ReachShape.Round(20), Regions = Reach() });
        EntityId hero = _world.Create(_entities.Make(new DefinitionId("wolf")) with { Name = new("hero") });
        using Journeys journeys = new(_world, _regions, _arrivals, new JourneyOptions());
        journeys.Bring([hero], new("cell_foot"));
        for (int step = 0; step < 20; step++)
        {
            journeys.Update();
            Run(1);
        }
        Assert.IsFalse(journeys.IsTravelling);
        Assert.AreSequenceEqual([], _told);

        _world.PutBodies([new BodyPlacement(hero, new NavigationPlace(new Vector3(70, 0, 4)))]);
        Run(8);
        Assert.AreSequenceEqual(["empty"], _told);
    }

    [TestMethod]
    public void WhoeverSetATriggerOffIsFoundAgainOnceTheyAreBackWithTheirRegion()
    {
        Start("""{ "id": "a", "on": [{ "died": "wolf_1" }], "delay": 10, "do": [{ "command": "greet", "who": "activator" }] }""",
            new RegionOptions { Awake = ReachShape.Round(20), Regions = Reach(), Away = static (_, _) => new DepartureDelay(1) });
        _regions.SetSource("party", InTheRoom);
        Run(8);
        EntityId killer = Find("wolf_4");
        _world.Request(_life.Kill, new Kill(Find("wolf_1")) { Source = killer });
        Run(1);

        _regions.SetSource("party", FarAway);
        Run(30);
        Assert.IsFalse(_world.View.TryFind(new("wolf_4"), out _));
        _regions.SetSource("party", InTheRoom);
        Run(80);

        Assert.AreNotEqual(killer, Find("wolf_4"));
        Assert.AreSequenceEqual(["hello wolf_4"], _told);
    }

    [TestMethod]
    public void WhoIsAwakeInARoomSetsATriggerOffBeforeWhoSleepsThere()
    {
        Start("""{ "id": "a", "on": [{ "inside": "room" }], "when": "ready", "do": [{ "command": "greet", "who": "activator" }] }""",
            new RegionOptions { Awake = ReachShape.Round(4), Regions = Reach() });
        foreach (float x in (float[])[20, 10, 29])
        {
            _regions.SetSource("party", new Vector3(x, 0, 4));
            Run(8);
        }

        _world.SetFact(new(_ready, 1));
        Run(8);

        Assert.AreSequenceEqual(["hello wolf_4"], _told);
    }

    [TestMethod]
    public void SignalsWaitUntilTheirThingIsAwakeAlsoOverALoad()
    {
        const string Sends = """
            { "command": "signal", "thing": "wolf_5", "by": "wolf_4", "whenAwake": true }, { "command": "signal", "thing": "wolf_5", "by": "wolf_3", "whenAwake": true },
            { "command": "signal", "thing": "wolf_2", "by": "wolf_3", "whenAwake": true }
            """;
        RegionOptions options = new() { Awake = ReachShape.Round(20), Regions = Reach(), Away = static (_, _) => new DepartureDelay(1) };
        Start($$"""
            { "id": "once", "when": "ready", "times": 1, "do": [{{Sends}}] },
            { "id": "again", "when": "ready", "times": 1, "resetsOnLoad": true, "do": [{ "command": "signal", "thing": "wolf_1", "by": "wolf_3", "whenAwake": true }] },
            { "id": "hears", "on": [{ "signal": "wolf_5" }], "times": 1, "do": [{ "command": "say", "text": "heard" }] }
            """, options);
        _regions.SetSource("party", InTheRoom);
        Run(10);
        _regions.SetSource("party", FarAway);
        Run(5);
        Assert.IsTrue(_world.View.IsAway(Find("wolf_5")));
        _world.SetFact(new(_ready, 1));
        Run(2);
        _world.Remove(Find("wolf_2"));
        Run(30);
        Assert.IsFalse(_world.View.TryFind(new("wolf_5"), out _));
        Assert.AreSequenceEqual([], _told);

        Take(WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson()).CreateWorld(_schema), options);
        _regions.SetSource("party", FarAway);
        Run(10);
        Assert.AreSequenceEqual([], _told);
        for (int visit = 0; visit < 2; visit++)
        {
            _regions.SetSource("party", InTheRoom);
            Run(20);
            _regions.SetSource("party", FarAway);
            Run(30);
        }

        Assert.AreSequenceEqual(["wolf_5 by wolf_4", "wolf_5 by wolf_3", "heard", "wolf_1 by wolf_3"], _told.OrderBy(static one => one.StartsWith("wolf_1", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ASignalOfSomebodyWithoutANameWaitsAlsoOverALoad()
    {
        RegionOptions options = new() { Awake = ReachShape.Round(20), Regions = Reach() };
        Start("""{ "id": "enters", "on": [{ "entered": "cell" }], "times": 1, "do": [{ "command": "signal", "thing": "wolf_5", "by": "activator", "whenAwake": true }] }""", options);
        _regions.SetSource("party", new Vector3(60, 0, 4));
        Run(10);
        _world.Create(_entities.Make(new DefinitionId("wolf"), new NavigationPlace(new(60, 0, 4))));
        Run(5);
        Assert.AreSequenceEqual([], _told);

        Take(WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson()).CreateWorld(_schema), options);
        _regions.SetSource("party", InTheRoom);
        Run(20);

        Assert.AreSequenceEqual(["wolf_5 by nobody"], _told);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "their region is not loaded")]
    [DataRow(true, DisplayName = "they are asleep")]
    public void ASceneOfASaveWaitsWithoutAWarningForSomebodyWhoIsElsewhere(bool isLoaded)
    {
        RegionOptions options = new() { Awake = ReachShape.Round(20), Regions = Reach(), Away = static (_, _) => new DepartureDelay(1000) };
        Start("", options, scenes: """{ "id": "round", "afterLoad": "beginsAgain", "roles": { "wolf_5": {} }, "steps": [{ "command": "say", "text": "goes" }, { "wait": 1000 }] }""");
        _regions.SetSource("party", InTheRoom);
        Run(10);
        _world.Attach(_world.Entity, new PlayScene(new("round")));
        Run(5);
        List<string> warnings = [];
        Take(WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson()).CreateWorld(_schema, logger: new ScenesTests.Warnings(warnings)), options);
        if (isLoaded)
        {
            _regions.SetSource("party", InTheRoom);
            Run(3);
            _regions.SetSource("party", FarAway);
        }
        Run(700);
        Assert.AreEqual(isLoaded, _world.View.TryFind(new("wolf_5"), out EntityId wolf) && _world.View.IsAway(wolf));
        Assert.AreSequenceEqual(["goes"], _told);

        _regions.SetSource("party", InTheRoom);
        Run(20);
        Assert.AreSequenceEqual(["goes", "goes"], _told);
        Assert.IsEmpty(warnings);
    }

    [TestMethod]
    public void WhoeverIsMadeAnewWhileASceneHasLetThemGoIsHeldAgain()
    {
        Start("", new RegionOptions { Awake = ReachShape.Round(20), Regions = Reach(), Away = static (_, _) => new DepartureDelay(1) }, scenes: """
            { "id": "a", "roles": { "wolf_5": {} }, "steps": [
              { "release": "wolf_5" }, { "until": "ready", "noLimit": true }, { "hold": "wolf_5" }, { "command": "obey", "who": "wolf_5" }, { "wait": 1 }] }
            """);
        _regions.SetSource("party", InTheRoom);
        Run(10);
        EntityId before = Find("wolf_5");
        _world.Attach(_world.Entity, new PlayScene(new("a")));
        Run(3);
        _regions.SetSource("party", FarAway);
        Run(30);
        Assert.IsFalse(_world.Exists(before));
        _regions.SetSource("party", InTheRoom);
        Run(10);
        _world.SetFact(new(_ready, 1));
        Run(3);

        Assert.AreSequenceEqual(["hello wolf_5"], _told);
    }

    // Somebody optional falls asleep with the others, and takes part again.
    [TestMethod]
    [DataRow(1000, null, DisplayName = "they sleep")]
    [DataRow(1, null, DisplayName = "they are made anew")]
    [DataRow(1000, "goesOn", DisplayName = "a save while it waits")]
    [DataRow(1000, "beginsAgain", DisplayName = "a save while it waits, and it begins again")]
    public void ARoundGoesOnOnceThePartyIsBack(double wolfSeconds, string? afterLoad)
    {
        RegionOptions options = new() { Awake = ReachShape.Round(20), Regions = Reach(), Away = (_, _) => new DepartureDelay(wolfSeconds) };
        Start("", options, scenes: $$"""
            { "id": "round", "whileAway": "waits", "afterLoad": "{{afterLoad ?? "goesOn"}}", "roles": { "wolf_1": { "optional": true }, "wolf_4": {}, "wolf_5": {} }, "steps": [
              { "command": "say", "text": "goes" }, { "repeat": [{ "wait": 2 }, { "command": "obey", "who": "wolf_1" }, { "command": "obey", "who": "wolf_5" }] }] }
            """);
        _regions.SetSource("party", InTheRoom);
        Run(10);
        EntityId before = Find("wolf_5");
        _world.Attach(_world.Entity, new PlayScene(new("round")));
        Run(2);
        _world.PutBodies([new BodyPlacement(before, new NavigationPlace(new Vector3(34, 0, 4)))]);
        Run(2);
        _regions.SetSource("party", FarAway);
        Run(50);
        Assert.AreEqual(wolfSeconds > 1, _world.Exists(before));
        Assert.AreSequenceEqual(["goes"], _told);
        if (afterLoad is not null)
        {
            Take(WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson()).CreateWorld(_schema), options);
            _regions.SetSource("party", FarAway);
            Run(20);
        }
        Assert.IsTrue(LevelScenes.IsOn(_world.View, new("round")));
        _told.Clear();

        _regions.SetSource("party", InTheRoom);
        Run(40);
        Assert.AreSequenceEqual(afterLoad == "beginsAgain" ? ["goes", "hello wolf_1", "hello wolf_5"] : ["hello wolf_1", "hello wolf_5"], _told);
        Assert.AreEqual(afterLoad == "beginsAgain" ? 30 : 34, _world.View.GetPlace(Find("wolf_5")).Position.X, 0.1f);
    }

    [TestMethod]
    [DataRow("not in the world")]
    [DataRow("asleep")]
    [DataRow("leaves")]
    [DataRow("comes")]
    public void WhoeverIsAwayInASceneGetsNoOrderAndIsReachedByWhatNeedsNobodyThere(string how)
    {
        Vector3 atTheKeeper = new(85, 0, 4);
        List<string> warnings = [];
        Start("", new RegionOptions { Awake = ReachShape.Round(20), Regions = Reach(), Away = (_, _) => new DepartureDelay(how == "not in the world" ? 1 : 1000) }, """
            , { "id": "keeper", "what": "wolf", "at": [85, 0, 4], "rules": { "hidden": { "rule": "things:hidden" } } }, { "id": "helper", "what": "wolf", "at": [87, 0, 4] },
              { "id": "gate", "what": "wolf", "at": [83, 0, 4] }
            """, """
            { "id": "a", "roles": { "keeper": { "optional": true }, "helper": { "optional": true }, "chief": { "optional": true } }, "steps": [
              { "until": "ready", "noLimit": true },
              { "command": "obey", "who": "keeper" }, { "command": "refuse", "who": "keeper", "ifFails": "end", "retryAfter": 9 }, { "command": "refuse", "who": ["keeper", "wolf_4"] },
              { "command": "show", "who": "keeper" }, { "command": "hide", "who": "helper" }, { "attach": { "rule": "things:hidden" }, "to": "helper" },
              { "command": "greet", "who": "chief" }, { "command": "say", "text": "done" }, { "wait": 0.5 }],
              "afterwards": [{ "command": "obey", "who": "keeper" }, { "command": "refuse", "who": "keeper" }, { "command": "hide", "who": "gate" }] }
            """, new ScenesTests.Warnings(warnings));
        _regions.SetSource("party", how is "asleep" or "leaves" ? atTheKeeper : InTheRoom);
        Run(30);
        if (how == "asleep")
        {
            _regions.SetSource("party", InTheRoom);
            Run(10);
        }
        _world.Attach(_world.Entity, new PlayScene(new("a")));
        Run(3);
        _regions.SetSource("party", how == "comes" ? atTheKeeper : InTheRoom);
        Run(10);
        Assert.AreEqual(how == "not in the world", !_world.View.TryFind(new("keeper"), out _));
        _world.SetFact(new(_ready, 1));
        Run(3);
        Assert.IsTrue(LevelScenes.IsOn(_world.View, new("a")) && _world.View.IsHidden(Find("helper")));
        if (how != "comes")
        {
            Run(20);
            Assert.Contains("'wolf_4'", Assert.ContainsSingle(warnings));
        }
        _regions.SetSource("party", atTheKeeper);
        Run(20);

        Assert.IsFalse(LevelScenes.IsOn(_world.View, new("a")));
        // Who is back at the end gets the order that comes afterwards.
        Assert.AreSequenceEqual(how == "comes" ? ["hello keeper", "done", "hello keeper"] : ["hello keeper", "done"], _told);
        Assert.IsFalse(_world.View.IsHidden(Find("keeper")) || _world.View.IsHidden(Find("helper")));
        Assert.IsTrue(_world.View.IsHidden(Find("gate")));
    }

    public void Dispose() => _regions?.Dispose();

    private EntityId Find(string name)
    {
        Assert.IsTrue(_world.View.TryFind(new(name), out EntityId found));
        return found;
    }

    private void TellInside(EntityId room)
    {
        List<EntityId> inside = [];
        _world.View.FindInside(room, inside);
        _told.Add($"{inside.Count} inside");
    }

    private static InterestSettings Reach() =>
        new(ReachShape.Round(210), ReachShape.Round(220), KeptSeconds: 5, RecheckDistance: 0.5f);

    private void Start(string triggers, RegionOptions options, string moreThings = "", string scenes = "", ScenesTests.Warnings? warnings = null)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["pieces/west.json"] = """[{ "id": "hall", "min": [0, 0, 0], "max": [100, 6, 8] }]""",
            ["entities/all.json"] = """[{ "id": "wolf", "body": { "radius": 0.4, "height": 1.8 } }]""",
            ["levels/west.json"] = $$"""
                [{ "id": "room", "volume": { "shape": { "kind": "box", "size": [30, 4, 8], "facing": 0 } }, "at": [20, 0, 4] },
                 { "id": "cell", "volume": { "shape": { "kind": "box", "size": [4, 4, 8], "facing": 0 } }, "at": [60, 0, 4] },
                 { "id": "wolf_1", "what": "wolf", "at": [8, 0, 4] }, { "id": "wolf_2", "what": "wolf", "at": [10, 0, 4] },
                 { "id": "wolf_3", "what": "wolf", "at": [12, 0, 4] }, { "id": "wolf_4", "what": "wolf", "at": [28, 0, 4] },
                 { "id": "wolf_5", "what": "wolf", "at": [30, 0, 4] }{{moreThings}}]
                """,
            ["triggers/all.json"] = $"[{triggers}]",
            ["scenes/all.json"] = $"[{scenes}]",
            ["arrivals/west.json"] = """[{ "id": "cell_foot", "at": [60, 0, 4], "facing": 0 }]""",
        });
        _life = setup.Rules.AddLife(new Hundred());
        setup.Rules.AddVolumes(new VolumeOptions());
        _map = setup.AddPieces();
        TellOperation<Said> say = new(static said => said.World);
        setup.Rules.AddOperation("say", say);
        setup.Commands.Add("say", [CommandParameter.Text("text")], say, static call => new Said(call.World.Entity, call.GetText("text"), default));
        setup.Commands.Add("greet", [CommandParameter.Somebody("who")], say, static call => new Said(call.World.Entity, "hello", call["who"]));
        setup.Commands.Add("obey", [CommandParameter.Actor("who")], say, static call => new Said(call.World.Entity, "hello", call["who"]));
        setup.Rules.AddRule("refused", 1, new RefusedRule());
        setup.Commands.Add("refuse", [CommandParameter.Several("who")], static call => new Attach(call["who"], new Refused()), waits: false);
        setup.AddHiding();
        _ready = setup.Facts.Add(new FactDefinition(new("ready"), FactType.Flag));
        _entities = setup.AddEntities(new EntityOptions { GetStates = _ => [_life.WithFull()] });
        setup.AddSpawners(new SpawnerOptions { Entities = _entities, Life = _life });
        _arrivals = setup.AddArrivals(_map);
        _levels = setup.AddLevels(_entities, pieces: _map);
        _triggers = setup.AddTriggers(new TriggerOptions
        {
            Levels = _levels,
            Kinds = new Dictionary<string, Func<WorldView, EntityId, bool>> { ["party"] = static (world, who) => world.TryGetName(who, out DefinitionId name) && name.Value == "hero" },
        });
        setup.AddScenes(new SceneOptions
        {
            Levels = _levels,
            Roles = new Dictionary<string, Func<WorldView, EntityId, EntityId>> { ["chief"] = static (world, _) => world.TryFind(new("keeper"), out EntityId found) ? found : default },
        });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
        Take(new World(schema, ticksPerSecond: 10, seed: 1, logger: warnings), options);
    }

    private void Take(World world, RegionOptions options)
    {
        _regions?.Dispose();
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.Events.Listen<Signal>(told => _told.Add($"{NameOf(told.Event.Thing)} by {NameOf(told.Event.By)}"));
        _world.Events.Listen<Said>(told => _told.Add(_world.View.TryGetName(told.Event.Who, out DefinitionId name) ? $"{told.Event.Text} {name}" : told.Event.Text));
        _triggers.Begin(_world);
        _regions = new WorldRegions(_world, _map, _levels, options);
    }

    private string NameOf(EntityId who) => _world.View.TryGetName(who, out DefinitionId name) ? name.Value : "nobody";

    private void Run(int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            foreach (string region in _regions.WantedRegions.Where(region => !_regions.IsLoaded(region)).ToList())
            {
                _regions.MarkLoaded(region);
            }
            _regions.Update();
            _world.Step();
            _world.Events.Deliver();
        }
    }
}
