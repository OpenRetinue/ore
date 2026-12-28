// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Tests.Regions;

[TestClass]
public sealed class JourneyTests : IDisposable
{
    private const int TicksPerSecond = 10;
    private const string Box = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [2, 2, 2], \"facing\": 0 } }";

    private static readonly NavigationMeshSettings Settings = new();
    private static readonly StackId Orders = new("orders") { IsLine = true };

    private readonly MemoryContentFiles _files = new()
    {
        ["entities/all.json"] = $$"""[{ "id": "post", {{Box}} }, { "id": "person", "body": { "radius": 0.4, "height": 1.8 } }]""",
        ["facts/all.json"] = """[{ "id": "shrine_found", "type": "flag" }]""",
        ["pieces/west.json"] = """[{ "id": "hall", "min": [0, -1, 0], "max": [32, 6, 8] }]""",
        ["pieces/cellar.json"] = """[{ "id": "vault", "min": [100, -1, 0], "max": [116, 6, 8] }]""",
        ["arrivals/west.json"] = """[{ "id": "hall_foot", "at": [4, 0, 4] }]""",
        ["arrivals/cellar.json"] = """[{ "id": "cellar_foot", "at": [104, 0, 4] }, { "id": "shrine", "at": [112, 0, 4], "opensWith": "shrine_found" }]""",
        ["levels/west.json"] = $$"""
            [{ "id": "stairs", {{Box}}, "at": [12, 0, 4], "rules": { "exit": { "rule": "regions:exit", "to": "cellar_foot", "when": "enter" } } },
             { "id": "door", {{Box}}, "at": [4, 0, 7], "rules": { "use": { "rule": "things:usable" }, "exit": { "rule": "regions:exit", "to": "cellar_foot" } } }]
            """,
        ["levels/cellar.json"] = $$"""
            [{ "id": "back", {{Box}}, "at": [104, 0, 4], "rules": { "exit": { "rule": "regions:exit", "to": "hall_foot", "when": "enter" } } }, { "id": "far_post", "what": "post", "at": [114, 0, 1] }, { "id": "farthest_post", "what": "post", "at": [115, 0, 1] },
             { "id": "guide", "what": "person", "at": [114, 0, 6] }, { "id": "guard", "what": "person", "at": [115, 0, 6] }]
            """,
    };

    private sealed record OpensWay(JourneyPlace To) : RuleParameters;

    private sealed class OpensWayRule : Rule<OpensWay>
    {
        protected internal override Lifetime? GetLifetime(OpensWay parameters) => Lifetime.UntilRemoved;
    }

    private readonly Dictionary<string, NavigationMesh> _ground;
    private readonly DotRecastNavigator _navigator = new(Settings);
    private readonly RuleSchema _schema;
    private readonly World _world;
    private readonly WorldRegions _regions;
    private readonly Arrivals _arrivals;
    private Journeys _journeys;
    private readonly Usables _usables;
    private readonly EntityId _walker;

    public JourneyTests()
    {
        GameSetup setup = new(_files);
        BodyMovement movement = setup.Rules.AddMovement(new MovementOptions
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
        setup.Rules.AddVolumes(new Simulation.Volumes.VolumeOptions());
        setup.Rules.AddRule("opens-a-way", 1, new OpensWayRule());
        RegionMap map = setup.AddPieces();
        Arrivals arrivals = _arrivals = setup.AddArrivals(map);
        ActorOrders orders = setup.Rules.AddOrders(new OrderOptions { Line = Orders });
        _usables = setup.AddUsables(new UsableOptions { Mechanisms = setup.AddMechanisms(), Movement = movement, Orders = orders });
        Levels levels = setup.AddLevels(setup.AddEntities(), pieces: map);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        _schema = schema;
        _ground = NavigationMesh.BuildRegions(
            new Dictionary<string, NavigationGeometry> { ["west"] = Floor(0, 32), ["cellar"] = Floor(100, 116) }, Settings).ToDictionary(static mesh => mesh.Region);
        _world = new World(schema, TicksPerSecond, seed: 1, navigator: _navigator, avoidance: new DotRecastAvoidance(1f / TicksPerSecond))
        {
            ThrowsOnRuleError = true,
        };
        InterestSettings reach = new(ReachShape.Round(20), ReachShape.Round(30), KeptSeconds: 1, RecheckDistance: 0.5f);
        _regions = new WorldRegions(_world, map, levels, new RegionOptions { Awake = reach.Loaded, Regions = reach, MostMadeInAStep = 1, MostWokenInAStep = 1 });
        _journeys = new Journeys(_world, _regions, arrivals, new JourneyOptions());
        _walker = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(4, 0, 4)) });
        _world.Land();
        _regions.AddSource(_walker);
    }

    [TestMethod]
    public void WaypointThatOpensWithSomebodysFactIsAProblem()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = """[{ "id": "mood", "type": "number", "of": "actor" }]""",
            ["pieces/west.json"] = """[{ "id": "hall", "min": [0, -1, 0], "max": [32, 6, 8] }]""",
            ["arrivals/west.json"] = """[{ "id": "hall_foot", "at": [4, 0, 4], "opensWith": "target.mood > 1" }]""",
        });
        setup.Facts.AddRole("target");
        setup.AddArrivals(setup.AddPieces());

        Assert.IsFalse(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));

        Assert.Contains("no 'target'", Assert.ContainsSingle(problems).Message);
    }

    [TestMethod]
    [DataRow("pieces/cellar.json", """[{ "id": "vault", "min": [100, -1, 0], "max": [116, 6, 8], "links": [{ "to": "hall", "at": [50, 0, 4] }] }]""", "neither 'vault' nor 'hall'")]
    [DataRow("pieces/cellar.json", """[{ "id": "vault", "min": [0, -1, 0], "max": [32, 6, 8] }]""", "box of 'hall'")]
    [DataRow("levels/west.json", """[{ "id": "stray", "volume": { "shape": { "kind": "box", "size": [2, 2, 2], "facing": 0 } }, "at": [60, 0, 4] }]""", "stands in no piece")]
    [DataRow("levels/west.json", """[{ "id": "stray", "volume": { "shape": { "kind": "box", "size": [2, 2, 2], "facing": 0 } }, "at": [4, 20, 4] }]""", "stands in no piece")]
    [DataRow("levels/west.json", """[{ "id": "stray", "volume": { "shape": { "kind": "box", "size": [2, 2, 2], "facing": 0 } }, "at": [60, 0, 4], "piece": "hall" }]""", "outside its piece 'hall'")]
    [DataRow("levels/west.json", """[{ "id": "stray", "volume": { "shape": { "kind": "box", "size": [2, 2, 2], "facing": 0 } }, "at": [104, 0, 4] }]""", "a piece of the region 'cellar'")]
    public void PiecesAndThingsThatTheRegionsCannotUseAreAProblem(string file, string content, string message)
    {
        _files["levels/west.json"] = "[]";
        _files["levels/cellar.json"] = "[]";
        _files[file] = content;
        GameSetup setup = new(_files);
        setup.Rules.AddVolumes(new Simulation.Volumes.VolumeOptions());
        RegionMap map = setup.AddPieces();
        setup.AddArrivals(map);
        setup.AddLevels(setup.AddEntities(), pieces: map);

        Assert.IsFalse(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));

        Assert.Contains(message, Assert.ContainsSingle(problems).Message);
    }

    [TestMethod]
    public void ExitThatIsUsedNeedsAThingThatCanBeUsed()
    {
        _files["levels/west.json"] = $$"""[{ "id": "door", {{Box}}, "at": [4, 0, 7], "rules": { "exit": { "rule": "regions:exit", "to": "cellar_foot" } } }]""";
        GameSetup setup = new(_files);
        setup.Rules.AddVolumes(new Simulation.Volumes.VolumeOptions());
        RegionMap map = setup.AddPieces();
        setup.AddArrivals(map);
        setup.AddLevels(setup.AddEntities(), pieces: map);

        Assert.IsFalse(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));

        Assert.Contains("needs the rule 'things:usable'", Assert.ContainsSingle(problems).Message);
    }

    [TestMethod]
    public void WhoWalksIntoAPassageArrivesBelowAndIsNotSentBack()
    {
        Run(1);
        _world.Attach(_walker, new Walk(new NavigationPlace(new(16, 0, 4)), speed: 3));

        RunUntil(() => _journeys.IsTravelling, seconds: 5);
        Assert.IsTrue(_world.View.IsAway(_walker));
        Assert.IsNotNull(_journeys.CheckSave());
        Run(2);

        Assert.IsFalse(_journeys.IsTravelling);
        Assert.IsFalse(_world.View.IsAway(_walker));
        Assert.AreEqual(104, _world.View.GetPlace(_walker).Position.X, 4);
        Assert.IsFalse(_world.View.TryGetWalk(_walker, out _));
        Run(10);
        Assert.IsGreaterThan(90, _world.View.GetPlace(_walker).Position.X);
    }

    [TestMethod]
    public void AnOrderEndsSinceItsWalkerLeavesOnAJourney()
    {
        UseJourneys(new JourneyOptions { Ends = [Orders] });
        Run(1);
        EntityId order = _world.Attach(_walker, new MoveTo(new Walk(new NavigationPlace(new(8, 0, 4)), speed: 3)));
        List<Ended> ends = [];
        using IDisposable listening = _world.Events.Listen<Ended>(happened =>
        {
            if (happened.Rule == order)
            {
                ends.Add(happened.Event);
            }
        });
        Step();

        Travel("cellar_foot");

        Assert.AreEqual(new Ended(EndReason.OwnerLeft), Assert.ContainsSingle(ends));
        Assert.IsFalse(_world.View.TryGetWalk(_walker, out _));
    }

    [TestMethod]
    public void WhoArrivesWhereTheGroundIsThereAlreadyIsNotSentBackWhenTheExitThereWakes()
    {
        Run(1);
        _world.ChangeGround(() => _navigator.Add(_ground["cellar"]));
        _regions.MarkLoaded("cellar");

        Travel("cellar_foot");
        Travel("hall_foot");
        Assert.IsTrue(_world.View.TryFind(new("back"), out EntityId back) && _world.View.IsAway(back));

        _world.Attach(_walker, new Walk(new NavigationPlace(new(16, 0, 4)), speed: 3));
        for (int step = 0; step < 60; step++)
        {
            Step();
        }

        Assert.AreEqual(104, _world.View.GetPlace(_walker).Position.X, 4);
    }

    // As a host does, with the ground of both regions kept.
    private void UseJourneys(JourneyOptions options)
    {
        _journeys.Dispose();
        _journeys = new Journeys(_world, _regions, _arrivals, options);
    }

    private void Travel(string? arrival)
    {
        if (arrival is not null)
        {
            Assert.IsTrue(_journeys.TryBegin(_walker, new(arrival), out _));
        }
        for (int step = 0; step < 20; step++)
        {
            Step();
        }
    }

    private void Step()
    {
        _regions.Update();
        _journeys.Update();
        _world.Step();
        _world.Events.Deliver();
    }

    [TestMethod]
    public void WhoFindsNoRoomOnArrivalWaitsAwayForIt()
    {
        UseJourneys(new JourneyOptions { Spread = 0.5f });
        Run(1);
        _world.ChangeGround(() => _navigator.Add(_ground["cellar"]));
        _regions.MarkLoaded("cellar");
        EntityId blocker = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(104, 0, 4)) });

        Travel("cellar_foot");
        Assert.IsTrue(_journeys.IsTravelling && _world.View.IsAway(_walker));
        _world.Remove(blocker);
        Travel(null);

        Assert.IsFalse(_journeys.IsTravelling || _world.View.IsAway(_walker));
        Assert.AreEqual(104, _world.View.GetPlace(_walker).Position.X, 1);
    }

    [TestMethod]
    public void SomebodyComesBackToWhereTheyOpenedAWay()
    {
        List<JourneyPlace> asked = [];
        UseJourneys(new JourneyOptions
        {
            Needs = (_, _, to) =>
            {
                asked.Add(to);
                return null;
            },
        });
        Run(1);
        _world.PutBodies([new(_walker, new(new Vector3(9, 0, 1)))]);
        Run(0.2f);
        JourneyPlace opened = new(_world.View.GetPlace(_walker).Position, "west", Facing: 1);
        EntityId way = _world.Attach(_walker, new OpensWay(opened));
        Assert.IsTrue(_journeys.TryBegin(_walker, new("cellar_foot"), out _));
        RunUntil(() => !_navigator.Pieces.Contains("west") && !_journeys.IsTravelling, seconds: 20);
        Assert.IsFalse(_navigator.Pieces.Contains("west"));
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream save = new();
        using (Utf8JsonWriter writer = new(save))
        {
            snapshot.Write(writer);
        }
        World loaded = World.Load(_schema, save.ToArray(), navigator: _navigator);

        Assert.IsTrue(_journeys.TryBegin(_walker, ((OpensWay)loaded.View.GetParameters(way)).To, out _));
        Assert.IsNotNull(_journeys.CheckSave());
        Run(3);

        Assert.IsFalse(_journeys.IsTravelling || _world.View.IsAway(_walker));
        Assert.AreEqual(0, Vector3.Distance(opened.At, _world.View.GetPlace(_walker).Position), 0.1f);
        Assert.AreEqual(1, _world.View.GetFacing(_walker), 0.01f);
        Assert.AreSequenceEqual([new JourneyPlace(new(104, 0, 4), "cellar") { Arrival = new("cellar_foot") }, opened], asked);
    }

    [TestMethod]
    [DataRow(104, 0, 30, 104, 8)]
    [DataRow(110, 5.5f, 4, 110, 4)]
    [DataRow(60, 0, 4, 100, 4)]
    public void WhoArrivesWhereTheGroundIsGoneComesToTheNearestOfThatRegion(float x, float y, float z, float nearX, float nearZ)
    {
        Run(1);
        Assert.IsTrue(_journeys.TryBegin(_walker, new JourneyPlace(new(x, y, z), "cellar"), out _));

        Run(3);

        Assert.IsFalse(_journeys.IsTravelling || _world.View.IsAway(_walker));
        Assert.AreEqual(0, Vector3.Distance(new(nearX, 0, nearZ), _world.View.GetPlace(_walker).Position), 1);
    }

    [TestMethod]
    [DataRow(104, "attic")]
    [DataRow(10000, "cellar")]
    public void NobodySetsOutForAPlaceThatCannotBe(float x, string region)
    {
        Assert.IsFalse(_journeys.TryBegin(_walker, new JourneyPlace(new(x, 0, 4), region), out Refusal? why));

        Assert.IsTrue(why!.IsMistake);
        Assert.IsFalse(_journeys.IsTravelling);
    }

    [TestMethod]
    public void AJourneyToWhereSomebodyStandsEndsWithThemThere()
    {
        Run(1);

        Travel("hall_foot");

        Assert.IsFalse(_journeys.IsTravelling || _world.View.IsAway(_walker));
    }

    [TestMethod]
    public void WhoStandsNearTheArrivalIsPutThereToo()
    {
        Run(1);
        _world.PutBodies([new(_walker, new(new Vector3(7, 0, 4)))]);
        Run(0.2f);

        Travel("hall_foot");

        Assert.IsFalse(_journeys.IsTravelling || _world.View.IsAway(_walker));
        Assert.AreEqual(4, _world.View.GetPlace(_walker).Position.X, 0.5f);
    }

    [TestMethod]
    public void AJourneyEndsAlsoIfOneWhoIsBackWalksOffWhileAnotherWaitsForRoom()
    {
        EntityId second = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(6, 0, 4)) });
        UseJourneys(new JourneyOptions { Spread = 1, Travellers = (_, who, all) => all.AddRange([who, second]) });
        Run(1);
        _world.ChangeGround(() => _navigator.Add(_ground["cellar"]));
        _regions.MarkLoaded("cellar");
        Assert.IsTrue(_journeys.TryBegin(_walker, new("cellar_foot"), out _));
        for (int step = 0; step < 50 && _world.View.GetPlace(second).Position.X < 100; step++)
        {
            Step();
        }
        // Others come to stand there in this very step, all around the first one.
        Vector3 first = _world.View.GetPlace(_walker).Position;
        List<EntityId> others = [];
        for (int index = 0; index < 25; index++)
        {
            Vector3 at = new(102 + (index % 5), 0, 2 + (index / 5));
            if (Vector3.Distance(at, first with { Y = 0 }) > 0.82f)
            {
                others.Add(_world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(at) }));
            }
        }
        Travel(null);
        Assert.AreEqual((false, true), (_world.View.IsAway(_walker), _world.View.IsAway(second)));

        _world.PutBodies([new(_walker, new(new Vector3(111, 0, 4)))]);
        Travel(null);
        others.ForEach(_world.Remove);
        Travel(null);

        Assert.IsFalse(_journeys.IsTravelling || _world.View.IsAway(second));
        Assert.AreEqual(111, _world.View.GetPlace(_walker).Position.X, 0.5f);
    }

    [TestMethod]
    public void WhoArrivesFindsEverythingThereAndEverybodyAwake()
    {
        Assert.IsTrue(_journeys.TryBegin(_walker, new("cellar_foot"), out _));
        Run(0.1f);
        RunUntil(() => !_world.View.IsAway(_walker), 5);
        Assert.IsFalse(_world.View.IsAway(_walker));

        Assert.IsTrue(_world.View.TryFind(new("farthest_post"), out _));
        Assert.IsTrue(_world.View.TryFind(new("guide"), out EntityId guide) && !_world.View.IsAway(guide));
        Assert.IsTrue(_world.View.TryFind(new("guard"), out EntityId guard) && !_world.View.IsAway(guard));
    }

    [TestMethod]
    public void AJourneyEndsWithoutWhoIsRemovedOnTheWay()
    {
        EntityId second = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(6, 0, 4)) });
        UseJourneys(new JourneyOptions { Travellers = (_, who, all) => all.AddRange([second, who]) });
        Run(1);
        Assert.IsTrue(_journeys.TryBegin(_walker, new("cellar_foot"), out _));
        Step();
        _world.Remove(second);

        Run(2);

        Assert.IsFalse(_journeys.IsTravelling || _world.Exists(second) || _world.View.IsAway(_walker));
        Assert.AreEqual(104, _world.View.GetPlace(_walker).Position.X, 1);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoIsAwayComesAlongOnlyIfTheyAreSureToComeBack(bool isSure)
    {
        EntityId sleeper = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(6, 0, 4)) });
        UseJourneys(new JourneyOptions { Travellers = (_, who, all) => all.AddRange([who, sleeper]) });
        Run(1);
        _world.ChangeGround(() => _navigator.Add(_ground["cellar"]));
        _regions.MarkLoaded("cellar");
        _world.Leave(sleeper, staysInVolumes: isSure, keepsBonds: isSure);
        Run(1);

        Travel("cellar_foot");

        Assert.AreEqual((104f, !isSure), (_world.View.GetPlace(_walker).Position.X, _world.View.IsAway(sleeper)), $"{_world.View.GetPlace(_walker).Position}");
        Assert.AreEqual(isSure ? 104 : 6, _world.View.GetPlace(sleeper).Position.X, isSure ? 2 : 0.1f);
    }

    [TestMethod]
    public void ADoorSendsWhoUsesItAndAWaypointWaitsForItsFact()
    {
        Run(1);
        Assert.AreEqual(new DefinitionId("regions:closed"), _journeys.Check(_walker, new("shrine"))?.Kind);
        _world.View.TryFind(new("door"), out EntityId door);
        _world.Request(_usables.Use, new UseThing(_walker, door, null));

        Run(3);

        Assert.AreEqual(104, _world.View.GetPlace(_walker).Position.X, 4);
    }

    [TestMethod]
    public void ExitThatIsRefusedTellsWhyToTheGame()
    {
        List<ExitRefused> told = [];
        UseJourneys(new JourneyOptions { Needs = (_, _, _) => new Refusal("an enemy is near"), Refused = told.Add });
        Run(1);
        _world.View.TryFind(new("door"), out EntityId door);
        _world.Request(_usables.Use, new UseThing(_walker, door, null));

        Run(3);

        ExitRefused refused = Assert.ContainsSingle(told);
        Assert.AreEqual((_walker, door, new DefinitionId("cellar_foot"), "an enemy is near"), (refused.Who, refused.Thing, refused.Arrival, refused.Why.Reason));
        Assert.IsFalse(_journeys.IsTravelling);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnExitThatFailsIsAskedOnceAndCanBeUsedAgain(bool failsNeeds)
    {
        bool fails = true;
        int asks = 0;
        bool Fail()
        {
            asks++;
            return fails ? throw new NotSupportedException() : true;
        }
        UseJourneys(failsNeeds ? new JourneyOptions { Needs = (_, _, _) => Fail() ? null : new Refusal("no") } : new JourneyOptions { Travellers = (_, _, _) => Fail() });
        _world.ThrowsOnRuleError = false;
        Run(1);
        _world.View.TryFind(new("door"), out EntityId door);
        _world.Request(_usables.Use, new UseThing(_walker, door, null));
        Run(3);
        Assert.AreEqual((1, false), (asks, _journeys.IsTravelling));

        fails = false;
        _world.Request(_usables.Use, new UseThing(_walker, door, null));
        Run(3);
        Assert.IsTrue(_journeys.IsTravelling || _world.View.GetPlace(_walker).Position.X > 90);
    }

    public void Dispose()
    {
        _journeys.Dispose();
        _regions.Dispose();
    }

    private static NavigationGeometry Floor(float from, float to)
    {
        Vector3[] vertices = [new(from, 0, 0), new(from, 0, 8), new(to, 0, 8), new(to, 0, 0)];
        return new() { Vertices = vertices, Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] };
    }

    private void Run(float seconds) => RunUntil(static () => false, seconds);

    private void RunUntil(Func<bool> isDone, float seconds)
    {
        for (int step = 0; step < seconds * TicksPerSecond && !isDone(); step++)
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
            _journeys.Update();
            _world.Step();
            _world.Events.Deliver();
        }
    }
}
