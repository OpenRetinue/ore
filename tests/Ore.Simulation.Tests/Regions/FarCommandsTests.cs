// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation.Actors;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Things.Moving;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Regions;

/// <summary>Commands and conditions about things of a region that is not loaded, with its ground really absent.</summary>
[TestClass]
public sealed class FarCommandsTests : IDisposable
{
    private const int TicksPerSecond = 10;
    private const string Box = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [1, 1, 1], \"facing\": 0 } }";

    private static readonly Vector3 InHall = new(4, 0, 4);
    private static readonly Vector3 InField = new(54, 0, 4);

    private static readonly string[] CanBeHidden = ["ghost", "trap", "untouched", "cloaked"];

    private static readonly NavigationMeshSettings Settings = new();

    private readonly MemoryContentFiles _files = new()
    {
        ["pieces/west.json"] = """[{ "id": "hall", "min": [0, -1, 0], "max": [32, 6, 8], "links": [{ "to": "field", "at": [32, 0, 4] }] }]""",
        ["pieces/east.json"] = """[{ "id": "field", "min": [32, -1, 0], "max": [64, 6, 8] }]""",
        ["entities/all.json"] = """[{ "id": "wolf", "body": { "radius": 0.4, "height": 1.8 } }]""",
        ["levels/east.json"] = $$"""
            [{ "id": "gate", {{Box}}, "at": [60, 0, 2], "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 0.2 } } },
             { "id": "den", "volume": { "shape": { "kind": "box", "size": [4, 4, 4], "facing": 0 } }, "at": [50, 0, 4] },
             { "id": "guard", "what": "wolf", "at": [50, 0, 5] }]
            """,
    };

    private readonly Dictionary<string, NavigationMesh> _ground = NavigationMesh.BuildRegions(
        new Dictionary<string, NavigationGeometry> { ["west"] = Floor(0, 32), ["east"] = Floor(32, 64) }, Settings).ToDictionary(static mesh => mesh.Region);

    private readonly DotRecastNavigator _navigator = new(Settings);
    private readonly Dictionary<string, int> _made = [];
    private readonly List<string> _told = [];
    private readonly RegionOptions _options;
    private FactNames _names = null!;
    private RuleSchema _schema = null!;
    private Life _life = null!;
    private RegionMap _map = null!;
    private Levels _levels = null!;
    private Mechanisms _mechanisms = null!;
    private World _world = null!;
    private WorldRegions _regions = null!;

    public FarCommandsTests() => _options = new()
    {
        Awake = ReachShape.Round(12),
        Regions = new(ReachShape.Round(10), ReachShape.Round(15), KeptSeconds: 2, RecheckDistance: 0.5f),
        Away = static (_, _) => new DepartureDelay(1),
        Making = (_, thing, one) =>
        {
            _made[thing.Id.Value] = _made.GetValueOrDefault(thing.Id.Value) + 1;
            return one;
        },
    };

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed record Hurried : RuleParameters;

    private sealed class HurriedRule : Rule<Hurried>, IContribute<MoveSpeed>
    {
        public void Contribute(RuleAnswer rule, in MoveSpeed question, Role role, Contributions contributions) => contributions.Multiply(1.5);
    }

    // Each is a command with its arguments, "-" for one that is left out, or "attach" and who gets a rule. They are given one after the other in one step.
    private sealed record Orders(IReadOnlyList<string> Lines) : RuleParameters;

    private sealed class OrdersRule(FarCommandsTests test, GameCommands commands) : Rule<Orders>, IReactTo<Attached>, IActionGiver
    {
        private readonly FarCommandsTests _test = test;
        private readonly GameCommands _commands = commands;

        public void React(RuleContext rule, in Attached happened)
        {
            foreach (string line in Parameters(rule).Lines)
            {
                string[] words = line.Split(' ');
                FactScope scope = new(_test._names, rule.World);
                if (words[0] == "attach")
                {
                    PlannedAction action = new(new GameAction { Attach = new Hidden(), To = words[1] }, _test._names, _commands, _test._levels);
                    Assert.IsTrue(action.Start(rule, scope, default, this));
                    continue;
                }
                Assert.IsTrue(_commands.TryRead(words[0], [.. words[1..].Select(static word => word == "-" ? null : word)], out PreparedCommand? command, out string? problem), problem);
                if (command.CanStart(scope))
                {
                    command.Start(rule, scope, this);
                }
                else
                {
                    _test._told.Add($"not started: {line}");
                }
            }
        }

        public void Follow<TOutcome>(Request<TOutcome> request)
            where TOutcome : struct => request.IfRefused(Report);

        public void FollowRule(RuleContext rule, in Attach attach) => Follow(rule.Attach(attach, out _));

        public void Report(RuleContext rule, Refusal why) => _test._told.Add(why.Reason);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhatIsFarAwayObeysAndIsAsItWasToldWhenSomebodyComes(bool isLoaded)
    {
        Start();
        Assert.IsFalse(IsThere("gate"));
        Assert.IsFalse(IsOpen());

        Give("move gate open", "hide [\"gate\",\"guard\",\"gate\"]");
        Assert.IsEmpty(_told);
        Assert.AreSequenceEqual(["east: 0", "gate: 1", "guard: 1"], [$"east: {_navigator.Pieces.Count(static region => region == "east")}", $"gate: {_made["gate"]}", $"guard: {_made["guard"]}"]);
        Assert.IsTrue(_world.View.IsAway(Find("gate")) && _world.View.IsAway(Find("guard")));
        Assert.IsTrue(GoesTo("open") && !GoesTo("closed"));
        LoadIf(isLoaded);

        Run(3);
        Assert.IsFalse(IsThere("gate") || IsThere("guard"));
        Assert.IsTrue(IsOpen() && GoesTo("open") && !GoesTo("closed"));
        Assert.IsFalse(IsThere("gate"));
        LoadIf(isLoaded);
        Assert.IsTrue(IsOpen());

        Come();
        Assert.IsTrue(IsOpen());
        Assert.IsTrue(_world.View.IsHidden(Find("gate")) && _world.View.IsHidden(Find("guard")));
        Assert.IsFalse(_world.View.IsAway(Find("guard")));
        Assert.AreEqual(50, _world.View.GetPlace(Find("guard")).Position.X, 0.1f);
    }

    [TestMethod]
    public void WhatWasOpenedNearbyIsOpenFromAfarAndCanBeClosedFromThere()
    {
        Start();
        Come();
        _world.Request(_mechanisms.Move, new(Find("gate"), "open"));
        Leave();
        Assert.IsFalse(IsThere("gate"));
        Assert.IsTrue(IsOpen());

        Give("move gate closed");
        Assert.IsTrue(IsThere("gate"));
        Leave();
        Assert.IsFalse(IsThere("gate"));
        Assert.IsFalse(IsOpen());
        Come();
        Assert.IsFalse(IsOpen());
    }

    [TestMethod]
    public void ARoomIsMadeForACommandWithWhoeverIsPlacedInIt()
    {
        Start();
        Give("attach den");

        List<EntityId> inside = [];
        _world.View.FindInside(Find("den"), inside);
        Assert.AreSequenceEqual([Find("guard")], inside);
        Assert.IsTrue(_world.View.IsHidden(Find("den")));
        Assert.IsFalse(IsThere("gate"));
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void WhoeverIsRemovedFromAfarIsGoneForGood(bool isDead, bool isLoaded)
    {
        Start();
        if (isDead)
        {
            Come();
            _world.Request(_life.Kill, new Kill(Find("guard")));
            Leave();
        }
        Give("remove guard");
        Assert.IsEmpty(_told);
        Assert.IsFalse(IsThere("guard"));
        SaveIf(isLoaded);

        Come();
        Assert.IsTrue(IsThere("gate"));
        Assert.IsFalse(IsThere("guard"));
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void WhoeverTheLevelHidesStaysShownOnceTheyWereShown(bool isNear, bool isSaved)
    {
        const string Hides = """ "rules": { "hidden": { "rule": "things:hidden" } } """;
        _files["levels/east.json"] = $$"""
            [{ "id": "ghost", "what": "wolf", "at": [50, 0, 5], {{Hides}} },
             { "id": "trap", "what": "wolf", "at": [52, 0, 5], "resetsOnLoad": true, {{Hides}} },
             { "id": "untouched", "what": "wolf", "at": [54, 0, 6], {{Hides}} },
             { "id": "cloaked", "what": "wolf", "at": [56, 0, 5] }]
            """;
        Start();
        if (isNear)
        {
            Come();
            Assert.AreEqual("ghost, trap, untouched", WhoIsHidden());
            _world.Attach(Find("cloaked"), new Hidden());
        }
        Give("show ghost", "show trap");
        Leave();
        SaveIf(isSaved);
        Come();
        Assert.AreEqual(isSaved ? "trap, untouched" : "untouched", WhoIsHidden());

        Give("hide ghost true false");
        Leave();
        SaveIf(isSaved);
        Come();
        Assert.AreEqual(isSaved ? "ghost, trap, untouched" : "ghost, untouched", WhoIsHidden());
        Assert.AreEqual(new Hidden { Targetable = false }, _world.View.FindParameters<Hidden>(Find("ghost")));

        Give("show ghost");
        Leave();
        Come();
        Assert.IsFalse(_world.View.IsHidden(Find("ghost")));

        string WhoIsHidden() => string.Join(", ", CanBeHidden.Where(name => _world.View.IsHidden(Find(name))));
    }

    [TestMethod]
    public void WhatIsGoneForGoodOrHasToBeThereBeforeIsNotMade()
    {
        Start();
        Give("test:greet guard", "test:look guard");
        Assert.AreSequenceEqual(["not started: test:greet guard", "not started: test:look guard"], _told);
        Assert.IsFalse(IsThere("guard"));
        _told.Clear();

        Come();
        _world.Remove(Find("gate"));
        Leave();
        Give("move gate open", "hide [\"gate\",\"guard\"]");
        Assert.AreSequenceEqual(["not started: move gate open", "'gate' is not there"], _told);
        Assert.IsFalse(IsThere("gate") || IsOpen());
        Assert.IsTrue(IsThere("guard"));
    }

    [TestMethod]
    public void APlatformIsMadeWhereItWasLeftAndIsThenSent()
    {
        _files["levels/east.json"] = $$$"""
            [{ "id": "lift", {{{Box}}}, "at": [50, 0, 4], "rules": {
                 "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"], "seconds": 1 },
                 "platform": { "rule": "things:platform", "stops": { "up": { "at": [54, 3, 4] } } } } }]
            """;
        Start();
        Come();
        Vector3 down = _world.View.GetVolume(Find("lift")).Position;
        _world.Request(_mechanisms.Move, new(Find("lift"), "up"));
        Run(1.5f);
        Leave();
        Assert.IsFalse(IsThere("lift"));

        Give("move lift down");
        Assert.AreEqual(down + new Vector3(4, 3, 0), _world.View.GetVolume(Find("lift")).Position);
        Assert.IsTrue(_mechanisms.TryGet(_world.View, Find("lift"), out MechanismStatus status));
        Assert.AreEqual("down", status.Wanted);
        Leave();
        Come();
        Assert.AreEqual(down, _world.View.GetVolume(Find("lift")).Position);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Saved at a waypoint while it waits")]
    public void APlatformThatWaitsForThePlaceOfAnotherStillWaitsWhenItIsMadeAgain(bool isSaved)
    {
        _files["levels/east.json"] = $$$"""
            [{ "id": "plate", {{{Box}}}, "at": [50, 0, 4], "rules": {
                 "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"], "seconds": 1 },
                 "platform": { "rule": "things:platform", "stops": { "open": { "at": [53, 0, 4] } } } } },
             { "id": "pillar", {{{Box}}}, "at": [50, -4, 4], "rules": {
                 "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"], "seconds": 1 },
                 "platform": { "rule": "things:platform", "stops": { "up": { "at": [50, 0, 4] } } } } }]
            """;
        _files["pieces/east.json"] = """[{ "id": "field", "min": [32, -5, 0], "max": [64, 6, 8] }]""";
        Start();
        // The plate is not in the world, and is where it begins.
        Give("move pillar up");
        Assert.IsFalse(IsThere("plate"));
        Leave();
        Come();
        Run(2);
        Assert.AreEqual((50, -4), (PlaceOf("plate").X, PlaceOf("pillar").Y));

        _world.Request(_mechanisms.Move, new(Find("plate"), "open"));
        Run(2.5f);
        Assert.AreEqual((53, 0), (PlaceOf("plate").X, PlaceOf("pillar").Y));

        _world.Request(_mechanisms.Move, new(Find("plate"), "closed"));
        Run(0.5f);
        SaveIf(isSaved);
        Leave();
        Come();
        Assert.AreEqual((53, 0), (PlaceOf("plate").X, PlaceOf("pillar").Y));

        _world.Request(_mechanisms.Move, new(Find("pillar"), "down"));
        Run(2.5f);
        Assert.AreEqual((50, -4), (PlaceOf("plate").X, PlaceOf("pillar").Y));
    }

    public void Dispose() => _regions?.Dispose();

    private static NavigationGeometry Floor(float from, float to) => new()
    {
        Vertices = [new(from, 0, 0), new(from, 0, 8), new(to, 0, 8), new(to, 0, 0)],
        Triangles = [0, 1, 2, 0, 2, 3],
        TriangleLayers = [1, 1],
    };

    // The game of this test does not say how fast anybody walks.
    [TestMethod]
    public void AWalkThatTakesAGivenTimeGoesOnWithWhatMakesTheWalkerFaster()
    {
        _files["levels/west.json"] = """[{ "id": "walker", "what": "wolf", "at": [4, 0, 4] }]""";
        Start();
        EntityId walker = Find("walker");
        _world.Attach(walker, new Hurried());
        Give("walk walker [8,0,4] - - 2");
        Run(1);
        Assert.AreEqual(6, _world.View.GetPlace(walker).Position.X, 0.3f);
        Run(1.2f);
        Assert.AreEqual(8, _world.View.GetPlace(walker).Position.X, 0.1f);
    }

    private void Start()
    {
        GameSetup setup = new(_files);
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
                NearGoalMeters = 0.6f,
                NearGoalSeconds = 1.5f,
            },
            AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Rules.AddRule("test:orders", 1, new OrdersRule(this, setup.Commands));
        setup.Rules.AddRule("test:hurried", 1, new HurriedRule());
        _life = setup.Rules.AddLife(new Hundred());
        setup.AddOrderCommands(setup.Rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }));
        _map = setup.AddPieces();
        _mechanisms = setup.AddMechanisms();
        setup.AddHiding();
        setup.Commands.Add("test:greet", [CommandParameter.Somebody("who").AsPresent()], static call => new Attach(call["who"], new Hidden()), waits: false);
        setup.Commands.Add("test:look", [CommandParameter.Place("at")], static call => new Attach(call["at"], new Hidden()), waits: false);
        _levels = setup.AddLevels(setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] }));
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        (_schema, _names) = (schema, setup.Facts);
        UseWorld(new World(schema, TicksPerSecond, seed: 1, navigator: _navigator));
        _regions.SetSource("party", InHall);
        Run(1);
    }

    private void UseWorld(World world)
    {
        _regions?.Dispose();
        _world = world;
        _world.ThrowsOnRuleError = true;
        _regions = new WorldRegions(_world, _map, _levels, _options);
    }

    private void Give(params string[] lines)
    {
        _world.Attach(_world.Entity, new Orders(lines));
        Run(1f / TicksPerSecond);
    }

    private void Come()
    {
        _regions.SetSource("party", InField);
        Run(1);
    }

    private void Leave()
    {
        _regions.SetSource("party", InHall);
        Run(6);
        Assert.AreSequenceEqual(["west"], _navigator.Pieces);
    }

    // As a host does: the ground that the regions want comes, and what they let go goes, between steps.
    private void Run(float seconds)
    {
        for (int step = 0; step < MathF.Round(seconds * TicksPerSecond); step++)
        {
            _regions.Update();
            foreach (string region in _regions.WantedRegions.Where(region => !_navigator.Pieces.Contains(region)).ToList())
            {
                _world.ChangeGround(() => _navigator.Add(_ground[region]));
                _regions.MarkLoaded(region);
            }
            while (_regions.TryLetGo(static _ => false, out string gone))
            {
                _world.ChangeGround(() => _navigator.Remove(gone));
            }
            _world.Step();
            _world.Events.Deliver();
        }
    }

    // At a waypoint, which keeps only what lasts.
    private void SaveIf(bool isSaved)
    {
        if (!isSaved)
        {
            return;
        }
        Assert.IsTrue(_world.TrySettle());
        byte[] save = WorldRecord.Take(_world, []).ToJson();
        foreach (string region in _navigator.Pieces.ToList())
        {
            _world.ChangeGround(() => _navigator.Remove(region));
        }
        UseWorld(WorldRecord.FromJson(save).CreateWorld(_schema, navigator: _navigator));
    }

    private void LoadIf(bool isLoaded)
    {
        if (!isLoaded)
        {
            return;
        }
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream save = new();
        using (Utf8JsonWriter writer = new(save))
        {
            snapshot.Write(writer);
        }
        UseWorld(World.Load(_schema, save.ToArray(), navigator: _navigator));
        _regions.SetSource("party", InHall);
        foreach (string region in _regions.RegionsToBring.ToList())
        {
            _regions.MarkLoaded(region);
        }
    }

    private bool IsOpen() => new FactScope(_names, _world.View).Ask("is_open", _levels.Find(new("gate"))!) == 1;

    private bool GoesTo(string position) =>
        new FactScope(_names, _world.View).Ask("goes_to", _levels.Find(new("gate"))!, new MechanismPosition(new(position))) == 1;

    private Vector3 PlaceOf(string name) => _world.View.GetVolume(Find(name)).Position;

    private bool IsThere(string name) => _world.View.TryFind(new(name), out _);

    private EntityId Find(string name) => _world.View.TryFind(new(name), out EntityId found) ? found : throw new AssertFailedException($"There is no '{name}'.");
}
