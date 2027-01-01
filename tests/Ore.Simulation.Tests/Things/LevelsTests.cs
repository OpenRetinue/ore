// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Microsoft.Extensions.Logging;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Things;

[TestClass]
public sealed class LevelsTests
{
    private const string Plate = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [2, 2, 2], \"facing\": 0 } }";

    private static readonly DefinitionId Captain = new("captain");

    private sealed record Saying(DefinitionId Id, Condition When) : IDefinition;

    private readonly MemoryContentFiles _files = new()
    {
        ["entities/all.json"] = """
            [{ "id": "gate", "volume": { "shape": { "kind": "box", "size": [4, 3, 0.5], "facing": 0 } },
               "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 0.5 } } },
             { "id": "crate", "body": { "radius": 0.5, "height": 1 }, "rules": { "blocks": { "rule": "things:blocks" } } },
             { "id": "coin", "isItem": true, "stack": 10 }]
            """,
        ["sayings/all.json"] = """[{ "id": "go", "when": "is_open(north_gate)" }]""",
    };

    private DefinitionCatalog<Saying> _sayings = null!;
    private Mechanisms _mechanisms = null!;
    private EntityDefinitions _entities = null!;
    private Levels _levels = null!;
    private FactNames _names = null!;

    private IReadOnlyList<ContentProblem> Build(out RuleSchema? schema)
    {
        GameSetup setup = new(_files);
        _names = setup.Facts;
        _names.AddRole("activator");
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Rules.AddItems(new ItemOptions());
        _sayings = setup.Content.AddDefinitions<Saying>("sayings");
        _mechanisms = setup.AddMechanisms();
        setup.AddClocks();
        setup.AddHiding();
        _entities = setup.AddEntities();
        _levels = setup.AddLevels(_entities);
        setup.TryBuild(out schema, out IReadOnlyList<ContentProblem> problems);
        return problems;
    }

    [TestMethod]
    public void LevelHasItsOwnThingsAndConditionsAskWhetherOneIsOpen()
    {
        _files["levels/castle/gates.json"] = """[{ "id": "north_gate", "what": "gate", "at": [0, 0, 12], "facing": 1.57 }]""";
        _files["levels/castle/plates.json"] = $$"""[{ "id": "plate", {{Plate}}, "at": [5, 0, 0] }]""";
        _files["levels/mine.json"] = $$"""[{ "id": "pit", {{Plate}}, "at": [0, 0, 0] }]""";
        Assert.IsEmpty(Build(out RuleSchema? schema));
        World world = new(schema!, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        FactScope scope = new(_names, world.View);
        Condition isOpen = _sayings.All[0].When;
        Assert.IsFalse(isOpen.Holds(scope));

        _levels.Create(world, "castle");
        world.Step();

        Assert.IsTrue(world.View.TryFind(new("north_gate"), out EntityId gate));
        Assert.AreEqual(new Vector3(0, 0, 12), world.View.GetVolume(gate).Position);
        Assert.IsTrue(world.View.TryFind(new("plate"), out _));
        Assert.IsFalse(world.View.TryFind(new("pit"), out _));
        world.Request(_mechanisms.Move, new MoveMechanism(gate, "open"));
        world.Step();
        world.Step();
        Assert.IsFalse(isOpen.Holds(scope));
        for (int step = 0; step < 5; step++)
        {
            world.Step();
        }
        Assert.IsTrue(isOpen.Holds(scope));
        Assert.ThrowsExactly<ArgumentException>(() => _levels.Create(world, "castel"));
    }

    [TestMethod]
    public void AConditionAsksWhereAThingWasSentBeforeItIsThere()
    {
        _files["levels/castle.json"] = """[{ "id": "gate", "what": "gate", "at": [0, 0, 0] }]""";
        _files["sayings/all.json"] = """[{ "id": "opens", "when": "goes_to(gate, open)" }, { "id": "closes", "when": "goes_to(gate, closed)" }]""";
        Assert.IsEmpty(Build(out RuleSchema? schema));
        World world = new(schema!, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        FactScope scope = new(_names, world.View);
        _levels.Create(world, "castle");
        world.Step();
        AssertGoes("closes");
        Assert.IsTrue(world.View.TryFind(new("gate"), out EntityId gate));

        Send("open");
        AssertGoes("opens");
        Send("closed");
        Assert.IsTrue(_mechanisms.TryGet(world.View, gate, out MechanismStatus status) && status.To == "open");
        AssertGoes("closes");
        for (int step = 0; step < 15; step++)
        {
            world.Step();
            AssertGoes("closes");
        }

        void Send(string position)
        {
            world.Request(_mechanisms.Move, new MoveMechanism(gate, position));
            world.Step();
        }

        void AssertGoes(string only) => Assert.AreEqual(only, string.Join(' ', _sayings.All.Where(saying => saying.When.Holds(scope)).Select(static saying => saying.Id)));
    }

    [TestMethod]
    [DataRow("gate, opne", "'gate' has no mechanism with a position 'opne'")]
    [DataRow("plate, open", "'plate' has no mechanism with a position 'open'")]
    public void AskingForAPositionThatAThingDoesNotHaveIsAProblem(string asked, string message)
    {
        _files["levels/castle.json"] = $$"""[{ "id": "gate", "what": "gate", "at": [0, 0, 0] }, { "id": "plate", {{Plate}}, "at": [5, 0, 0] }]""";
        _files["sayings/all.json"] = $$"""[{ "id": "go", "when": "goes_to({{asked}})" }]""";

        ContentProblem problem = Assert.ContainsSingle(Build(out _));

        Assert.AreEqual("sayings/all.json", problem.Path);
        Assert.Contains(message, problem.Message);
    }

    [TestMethod]
    public void RulesOfAThingAreLaidOverThoseOfWhatItIs()
    {
        _files["levels/castle.json"] = """
            [{ "id": "gate", "what": "gate", "at": [0, 0, 0], "rules": { "mechanism": { "startsAt": "open" }, "cycle": { "rule": "things:cycle", "every": 9 } } },
             { "id": "other", "what": "gate", "at": [9, 0, 0] }]
            """;
        _files["sayings/all.json"] = """[{ "id": "go", "when": "is_open(gate) and not is_open(other)" }]""";
        Assert.IsEmpty(Build(out RuleSchema? schema));
        World world = new(schema!, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };

        _levels.Create(world, "castle");
        world.Step();

        Assert.IsTrue(_sayings.All[0].When.Holds(new FactScope(_names, world.View)));
        Assert.IsTrue(world.View.TryFind(new("gate"), out EntityId gate));
        Assert.IsTrue(_entities.TryGet(world.View, gate, out EntityDefinition? what));
        Assert.AreEqual(new DefinitionId("gate"), what.Id);
        List<EntityId> rules = [];
        world.View.FindRules(gate, rules);
        Assert.HasCount(2, rules);
    }

    [TestMethod]
    public void ThingThatInheritsKeepsTheRulesOfItsParent()
    {
        _files["levels/castle.json"] = $$"""
            [{ "id": "gate", "what": "gate", "at": [0, 0, 0], "rules": { "mechanism": { "startsAt": "open" } } },
             { "id": "twin", "inherits": "gate", "at": [9, 0, 0] },
             { "id": "plate", {{Plate}}, "at": [0, 0, 9], "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "startsAt": "open", "seconds": 1 } } },
             { "id": "plate_twin", "inherits": "plate", "at": [9, 0, 9] },
             { "id": "other_twin", "inherits": "gate", "what": "other", "at": [18, 0, 0] }]
            """;
        _files["entities/all.json"] = """
            [{ "id": "gate", "volume": { "shape": { "kind": "box", "size": [4, 3, 0.5], "facing": 0 } },
               "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 0.5 } } },
             { "id": "other", "inherits": "gate" }]
            """;
        _files["sayings/all.json"] = """[{ "id": "go", "when": "is_open(gate) and is_open(twin) and is_open(plate) and is_open(plate_twin) and is_open(other_twin)" }]""";
        Assert.IsEmpty(Build(out RuleSchema? schema));
        World world = new(schema!, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };

        _levels.Create(world, "castle");
        world.Step();

        Assert.IsTrue(_sayings.All[0].When.Holds(new FactScope(_names, world.View)));
    }

    [TestMethod]
    public void ThingThatInheritsFromSeveralHasTheRulesOfAllOfThem()
    {
        _files["levels/castle.json"] = $$"""
            [{ "id": "gate", "what": "gate", "at": [0, 0, 0], "rules": { "mechanism": { "startsAt": "open" } } },
             { "id": "clockwork", "what": "gate", "at": [9, 0, 0], "rules": { "cycle": { "rule": "things:cycle", "every": 9 } } },
             { "id": "both", "inherits": ["gate", "clockwork"], "at": [18, 0, 0] },
             { "id": "plate", {{Plate}}, "at": [0, 0, 9], "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "startsAt": "open", "seconds": 1 } } },
             { "id": "clock_plate", {{Plate}}, "at": [9, 0, 9], "rules": { "cycle": { "rule": "things:cycle", "every": 9 } } },
             { "id": "both_plates", "inherits": ["plate", "clock_plate"], "at": [18, 0, 9] }]
            """;
        _files["entities/all.json"] = """
            [{ "id": "gate", "volume": { "shape": { "kind": "box", "size": [4, 3, 0.5], "facing": 0 } },
               "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 0.5 } } }]
            """;
        _files["sayings/all.json"] = """[{ "id": "go", "when": "is_open(both) and is_open(both_plates)" }]""";
        Assert.IsEmpty(Build(out RuleSchema? schema));
        World world = new(schema!, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };

        _levels.Create(world, "castle");
        world.Step();

        Assert.IsTrue(_sayings.All[0].When.Holds(new FactScope(_names, world.View)));
        foreach (string name in (string[])["both", "both_plates"])
        {
            Assert.IsTrue(world.View.TryFind(new(name), out EntityId thing) && world.View.FindParameters<Cycle>(thing) is not null, name);
        }
    }

    [TestMethod]
    [DataRow("\"bad:id:colon\"")]
    [DataRow("3")]
    public void ThingThatInheritsAndIsMadeFromNoIdIsAProblem(string what)
    {
        _files["levels/castle.json"] = $$"""
            [{ "id": "north_gate", "what": "gate", "at": [0, 0, 0], "rules": { "mechanism": { "startsAt": "open" } } },
             { "id": "tall", "inherits": "north_gate", "at": [9, 0, 0], "rules": { "mechanism": { "seconds": 2 } } },
             { "id": "bad", "inherits": "tall", "what": {{what}}, "at": [18, 0, 0] }]
            """;

        Assert.AreEqual(3, Assert.ContainsSingle(Build(out _)).Line);
    }

    [TestMethod]
    public void ThingThatIsNoLongerMadeFromAnythingHasNoRulesOfWhatItWas()
    {
        _files["levels/castle.json"] = $$"""
            [{ "id": "north_gate", "what": "gate", "at": [0, 0, 0], "rules": { "cycle": { "rule": "things:cycle", "every": 9 } } },
             { "id": "clock", "inherits": "north_gate", "what": null, {{Plate}}, "at": [9, 0, 0] }]
            """;
        Assert.IsEmpty(Build(out RuleSchema? schema));
        World world = new(schema!, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _levels.Create(world, "castle");
        world.Step();

        Assert.IsTrue(world.View.TryFind(new("clock"), out EntityId clock));
        Assert.IsNotNull(world.View.FindParameters<Cycle>(clock));
        Assert.IsNull(world.View.FindParameters<Mechanism>(clock));
    }

    [TestMethod]
    public void ThingOfAnUnknownKindIsReportedOnceWhereConditionsAskAboutIt()
    {
        _files["levels/castle.json"] = """[{ "id": "north_gate", "what": "gat", "at": [0, 0, 0] }]""";

        ContentProblem problem = Assert.ContainsSingle(Build(out _));

        Assert.AreEqual("levels/castle.json", problem.Path);
        Assert.Contains("'gat'", problem.Message);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void GroundCanBePreparedForTheDoorsAndIfNotTheLogSaysSoOnce(bool isPrepared)
    {
        _files["levels/castle.json"] = """
            [{ "id": "north_gate", "what": "gate", "at": [0, 1.5, 0], "facing": 1.57, "rules": { "blocks": { "rule": "things:blocks", "in": ["closed"] } } },
             { "id": "other", "what": "gate", "at": [4, 1.5, 0], "facing": 1.57, "rules": { "blocks": { "rule": "things:blocks", "in": ["closed"] } } },
             { "id": "crate", "what": "crate", "at": [-4, 0, 4], "facing": 0.5 },
             { "id": "wide_crate", "what": "crate", "at": [4, 0, 4], "facing": 0.5, "rules": { "blocks": { "size": [3, 1, 1] } } },
             { "id": "curtain", "what": "gate", "at": [0, 1.5, 4], "rules": { "blocks": { "rule": "things:blocks", "in": ["closed"], "ground": false } } }]
            """;
        Assert.IsEmpty(Build(out RuleSchema? schema));
        IReadOnlyDictionary<ulong, NavigationObstacle> doors = _levels.FindObstacles("castle");
        Assert.HasCount(4, doors);
        NavigationMesh floor = NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = [new(-9, 0, -9), new(-9, 0, 9), new(9, 0, 9), new(9, 0, -9)],
                Triangles = [0, 1, 2, 0, 2, 3],
                TriangleLayers = [1, 1],
                PreparedObstacles = isPrepared ? doors : new Dictionary<ulong, NavigationObstacle>(),
            },
            new NavigationMeshSettings());
        Notes notes = new();
        DotRecastNavigator navigator = new(floor);
        for (int time = 0; time < 2; time++)
        {
            World world = new(schema!, ticksPerSecond: 10, seed: 1, logger: notes, navigator: navigator) { ThrowsOnRuleError = true };
            _levels.Create(world, "castle");
            world.Step();
        }
        Assert.HasCount(isPrepared ? 0 : 1, notes.Lines, string.Join('\n', notes.Lines));
    }

    [TestMethod]
    public void TheDoorsOfTwoRegionsGoIntoOneBuildOfTheGround()
    {
        _files["levels/east.json"] = """[{ "id": "east_gate", "what": "gate", "at": [20, 1.5, 2], "rules": { "blocks": { "rule": "things:blocks", "in": ["closed"] } } }]""";
        _files["levels/west.json"] = """[{ "id": "north_gate", "what": "gate", "at": [4, 1.5, 2], "rules": { "blocks": { "rule": "things:blocks", "in": ["closed"] } } }]""";
        Assert.IsEmpty(Build(out _));

        Assert.HasCount(2, NavigationMesh.BuildRegions(
            new Dictionary<string, NavigationGeometry> { ["east"] = GroundOf("east", 16), ["west"] = GroundOf("west", 0) }, new NavigationMeshSettings()));

        NavigationGeometry GroundOf(string level, float from) => new()
        {
            Vertices = [new(from, 0, 0), new(from, 0, 4), new(from + 16, 0, 4), new(from + 16, 0, 0)],
            Triangles = [0, 1, 2, 0, 2, 3],
            TriangleLayers = [1, 1],
            PreparedObstacles = _levels.FindObstacles(level),
        };
    }

    private sealed class Notes : ILogger<World>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }

    [TestMethod]
    public void VolumeOfALevelCanHaveRulesOfItsOwn()
    {
        _files["levels/castle.json"] = $$"""
            [{ "id": "north_gate", {{Plate}}, "at": [0, 0, 0], "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "startsAt": "open", "seconds": 1 } } }]
            """;
        Assert.IsEmpty(Build(out RuleSchema? schema));
        World world = new(schema!, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _levels.Create(world, "castle");
        world.Step();
        Assert.IsTrue(_sayings.All[0].When.Holds(new FactScope(_names, world.View)));
    }

    [TestMethod]
    public void AskingWhetherAThingIsOpenNeedsAPositionOpen()
    {
        _files["entities/all.json"] = """[{ "id": "gate", "volume": { "shape": { "kind": "box", "size": [4, 3, 0.5], "facing": 0 } }, "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["shut", "ajar"] } } }]""";
        _files["levels/castle.json"] = """[{ "id": "north_gate", "what": "gate", "at": [0, 0, 0] }]""";

        ContentProblem problem = Assert.ContainsSingle(Build(out _));

        Assert.AreEqual("sayings/all.json", problem.Path);
        Assert.Contains("'north_gate' has no mechanism with a position 'open'", problem.Message);
    }

    [TestMethod]
    public void WrongThingIsAProblemWithItsLine()
    {
        _files["levels/castle.json"] = """[{ "id": "north_gate", "what": "gate", "at": [0, 0, 12] }]""";
        WrongRecords.AssertEachIsAProblem(
            "levels/mine.json",
            records =>
            {
                _files["levels/mine.json"] = $"[\n{records}]";
                return Build(out _);
            },
            [
                new(""" "at": [0, 0, 0], "what": "gate", "rules": { "mechanism": { "seconds": "soon" } } """, "Mechanism"),
                new(""" "at": [0, 0, 0], "what": "gate", "respawns": { "chance": 0 } """, "'respawns' is"),
                new(""" "at": [0, 0, 0], "what": "gate", "respawns": { "chance": 1.5 } """, "'respawns' is"),
                new(""" "at": [0, 0, 0], "what": "gate", "rules": { "mechanism": { "startsAt": "ajar" } } """, "ajar"),
                new($$""" "at": [0, 0, 0], {{Plate}}, "rules": { "cycle": { "rule": "things:cycle", "every": "soon" } } """, "Cycle"),
                new(""" "at": [0, 0, 0], "what": "gat", "rules": { } """, "'gat'"),
                new($$""" "at": [0, 0, 0], {{Plate}}, "rules": { "b": { "rule": "things:blocks", "in": ["closed"] } } """, "it has none"),
                new(""" "at": [0, 0, 0], "what": "gate", "rules": { "b": { "rule": "things:blocks", "in": ["shut"] } } """, "'shut', which is no position"),
                new(""" "at": [0, 0, 0], "what": "crate", "rules": { "blocks": { "shots": true } } """, "a shot strikes the body itself"),
                new(""" "at": [0, 0, 0], "what": "crate", "rules": { "blocks": { "size": [1, 0, 1] } } """, "each number of 'size'"),
                new(""" "at": [0, 0, 0], "what": "gate", "rules": { "b": { "rule": "things:blocks", "in": ["closed"], "size": [1, 1, 1] } } """, "only for a body"),
                new(""" "at": [0, 0, 0], "what": "gate", "rules": { "m": { "rule": "things:mechanism", "positions": ["a", "b"] } } """, "more than one mechanism"),
                new(""" "at": [0, 0, 0], "what": "gate", "rules": { "p": { "rule": "things:platform", "stops": { "shut": { "at": [0, 1, 0] }, "open": { "at": [0, 2, 0] } } } } """, "'shut', which is no position"),
                new(""" "at": [0, 0, 0], "what": "gate", "rules": { "mechanism": { "moves": [{ "to": "ajar", "seconds": 1 }] } } """, "no position 'ajar'"),
                new(""" "at": [0, 0, 0], "what": "gate", "rules": { "mechanism": { "moves": [{ "seconds": 1 }] } } """, "entry 1 of 'moves' has neither"),
                new(""" "at": [0, 0, 0], "what": "gate", "rules": { "mechanism": { "moves": [{ "to": "open", "seconds": 1 }, { "from": "closed", "to": "open", "seconds": 2 }] } } """, "entry 2 of 'moves' never counts"),
                new(""" "at": [0, 0, 60], "what": "gate", "rules": { "p": { "rule": "things:platform", "stops": { "open": { "at": [0, 2, 0] } }, "moves": [{ "to": "ajar", "easing": "in" }] } } """, "'moves' name 'ajar'"),
                new(""" "at": [0, 0, 30], "what": "gate", "rules": { "p": { "rule": "things:platform", "stops": { "open": { "joins": false } } } } """, "'closed', 'open' have no 'at'"),
                new($$""" "at": [0, 0, 0], {{Plate}}, "rules": { "p": { "rule": "things:platform", "stops": { } } } """, "needs a mechanism"),
                new(""" "at": [0, 0, 0], "what": "gate", "rules": { "p": { "rule": "things:platform", "carries": false, "stops": { "open": { "at": [0, 2, 0], "joins": false } } } } """, "'joins' says nothing there"),
                new(""" "at": [0, 0, 0], "what": "gate", "rules": { "g": { "rule": "things:ground", "in": ["shut"] } } """, "ground in 'shut', which is no position"),
                new(""" "at": [0, 0, 0], "what": "gate", "rules": { "h": { "rule": "things:hidden", "inTheWay": false } } """, "AddHiding was not given"),
                new(""" "id": "activator", "at": [0, 0, 0], "what": "gate" """, "name of a role"),
                new(""" "id": "North_Gate", "at": [0, 0, 0], "what": "gate" """, "North_Gate"),
                new(""" "at": [0, 0, 0], "what": "gat" """, "'gat'"),
                new(""" "at": [0, 0, 9000], "what": "gate" """, "8192"),
                new(""" "at": [0, 0, 0], "what": "gate", "amount": 2 """, "Only an item has an amount"),
                new(""" "at": [0, 0, 0], "what": "coin", "amount": 0 """, "Only an item has an amount"),
                new(""" "at": [0, 0, 0], "what": "coin", "resetsOnLoad": true """, "a load would make a second one"),
                new(""" "at": [0, 0, 0], "what": "coin", "amount": 11 """, "'coin' has a stack of 10"),
                new(""" "at": [0, 0, 0] """, "either 'what' or a 'volume'"),
            ]);
    }

    [TestMethod]
    public void TwoPlatformsThatBeginAtOnePlaceAreAProblemThatNamesBoth()
    {
        Assert.IsEmpty(BuildWith("closed"));

        ContentProblem problem = Assert.ContainsSingle(BuildWith("open"));

        Assert.AreEqual(3, problem.Line);
        Assert.Contains("Its stop 'open' lies where 'lift' has its stop 'open', and both are there at the beginning", problem.Message);

        IReadOnlyList<ContentProblem> BuildWith(string startOfLift)
        {
            _files["levels/castle.json"] = $$$"""
                [{ "id": "north_gate", "what": "gate", "at": [0, 0, 12] },
                 { "id": "lift", "what": "gate", "at": [0, 0, 0], "rules": { "mechanism": { "startsAt": "{{{startOfLift}}}" }, "p": { "rule": "things:platform", "stops": { "open": { "at": [0, 5, 0] } } } } },
                 { "id": "basket", "what": "gate", "at": [9, 0, 0], "rules": { "mechanism": { "startsAt": "open" }, "p": { "rule": "things:platform", "stops": { "open": { "at": [1, 5, 0] } } } } }]
                """;
            return Build(out _);
        }
    }

    [TestMethod]
    public void NameBelongsToOneAtATimeAlsoAfterALoad()
    {
        RuleSchema schema = new RuleSchemaBuilder().Build(new ContentReader());
        World world = new(schema, ticksPerSecond: 10, seed: 1);
        EntityId first = world.Create(new NewEntity { Name = Captain });
        EntityId second = world.Create(new NewEntity { Name = new DefinitionId("Captain") });
        world.Step();
        Assert.IsFalse(world.Exists(second));
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        byte[] save = snapshot.ToJson();

        world = World.Load(schema, save);

        Assert.IsTrue(world.View.TryFind(Captain, out EntityId found));
        Assert.AreEqual(first, found);
        world.Remove(first);
        world.Step();
        Assert.IsFalse(world.View.TryFind(Captain, out _));
        EntityId third = world.Create(new NewEntity { Name = Captain });
        world.Step();
        Assert.IsTrue(world.View.TryFind(Captain, out found));
        Assert.AreEqual(third, found);
    }
}
