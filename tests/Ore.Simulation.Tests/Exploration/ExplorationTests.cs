// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Exploration;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Exploration;

// A street of 40 m along X and 20 m along Z, with a wall 3 m high across it at X = 20 and a door in its middle. Fields lie beyond it, and a cave below.
[TestClass]
public sealed class ExplorationTests
{
    private static readonly ExploredLayer Street = new("town");
    private static readonly ExploredLayer Cave = new("town", "cave");

    private readonly MemoryContentFiles _files = new()
    {
        ["pieces/town.json"] = """
            [{ "id": "street", "min": [0, -1, 0], "max": [40, 12, 20], "links": [{ "to": "fields", "at": [40, 0, 10] }] },
             { "id": "cave", "min": [0, -10, 0], "max": [40, -2, 20], "floor": "cave" }]
            """,
        ["pieces/fields.json"] = """[{ "id": "fields", "min": [40, -1, 0], "max": [60, 12, 20] }]""",
        ["arrivals/town.json"] = """[{ "id": "well", "at": [15, 0, 3] }, { "id": "yard", "at": [25, 0, 10] }]""",
        ["levels/town.json"] = """[{ "id": "statue", "what": "stone", "at": [9, 0, 9] }]""",
        ["sayings/all.json"] = """[{ "id": "well", "when": "explored(well) >= 1" }, { "id": "yard", "when": "explored(yard) > 0" }, { "id": "statue", "when": "explored(statue) > 0" }]""",
        ["entities/all.json"] = """
            [{ "id": "stone", "body": { "radius": 0.4, "height": 1 } },
             { "id": "door", "volume": { "shape": { "kind": "box", "size": [0.4, 3, 4], "facing": 0 }, "offset": [0, 1.5, 0] },
               "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["closed", "open"] }, "blocks": { "rule": "things:blocks", "in": ["closed"] } } }]
            """,
    };

    // Solid below a plane that rises along X, and counts how often sight is asked for.
    private sealed class Hill(float slope) : ISolidGround
    {
        public int Asked { get; set; }

        public bool IsLevel => slope == 0;

        public bool TryFindGround(Vector3 point, float reach, out GroundHit ground)
        {
            ground = default;
            return false;
        }

        public bool IsClear(Vector3 start, Vector3 target)
        {
            Asked++;
            return start.Y >= slope * start.X && target.Y >= slope * target.X;
        }

        public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit)
        {
            hit = default;
            return false;
        }
    }

    private sealed record Saying(DefinitionId Id, Condition When) : IDefinition;

    private readonly List<AreaExplored> _told = [];
    private readonly List<EntityId> _explorers = [];
    private ExplorationOptions _options;
    private GameSetup _setup = null!;
    private RuleSchema _schema = null!;
    private Mechanisms _mechanisms = null!;
    private EntityDefinitions _entities = null!;
    private DefinitionCatalog<Saying> _sayings = null!;
    private Simulation.Exploration.ExploredRegions _exploration = null!;
    private Hill _hill = new(0);
    private bool _hasWall = true;
    private World _world = null!;
    private EntityId _hero;
    private EntityId _door;

    public ExplorationTests() => _options = new() { FindExplorers = (_, found) => found.AddRange(_explorers), WholeWithinMeters = 20, NoneBeyondMeters = 30, ChecksPerStep = 10_000 };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AWallHidesWhatIsBehindItAndADoorThatOpensShowsItWithoutAStep(bool loadsAsItOpens)
    {
        Start(new(10, 0, 10));
        Step(3);
        Assert.AreEqual(1, DegreeAt(15, 3));
        Assert.AreEqual(1, DegreeAt(20.1f, 3), "The wall itself is seen.");
        Assert.AreEqual(0, DegreeAt(25, 10));

        _world.Request(_mechanisms.Move, new(_door, "open"));
        Step(1);
        if (loadsAsItOpens)
        {
            Load();
        }
        Step(3);

        Assert.AreEqual(1, DegreeAt(25, 10));
        Assert.AreEqual(0, DegreeAt(25, 1));
    }

    [TestMethod]
    public void ASquareKeepsTheHighestDegreeAndOneOutOfReachHasNone()
    {
        _options = _options with { WholeWithinMeters = 4, NoneBeyondMeters = 10 };
        Start(new(5, 0, 5));
        Step(2);
        float before = DegreeAt(13, 5);
        Assert.IsTrue(before is > 0 and < 1, $"{before}");
        Assert.AreEqual((1, 0), (DegreeAt(7, 5), DegreeAt(17, 5)));

        Put(new(9, 0, 5));
        Step(2);
        float nearer = DegreeAt(13, 5);
        Assert.IsGreaterThan(before, nearer);
        Put(new(1, 0, 5));
        Step(2);
        Assert.AreEqual((nearer, 1), (DegreeAt(13, 5), DegreeAt(9, 5)));
    }

    [TestMethod]
    public void EachFloorHasItsOwnSquaresAndOneSeesOnIntoTheNextRegion()
    {
        _hasWall = false;
        Start(new(35, 0, 10));
        Step(2);
        Assert.AreEqual((1, 0), (DegreeAt(35, 10), DegreeAt(35, 10, -5)));
        Assert.AreEqual(1, DegreeAt(45, 10));

        Put(new(5, -5, 10));
        Step(2);
        Assert.AreEqual((1, 0), (DegreeAt(5, 10, -5), DegreeAt(5, 10)));
    }

    [TestMethod]
    public void APieceIsFoundUpToItsBordersAlsoFarAwayInAWideWorld()
    {
        _files["pieces/far.json"] = """[{ "id": "far", "min": [-8000, 0, -7001], "max": [-7990, 5, -6000] }]""";
        Start(new(5, 0, 5));

        foreach (Vector3 corner in (Vector3[])[new(-8000, 0, -7001), new(-7990, 5, -6000), new(-7995, 2, -6500)])
        {
            Assert.IsTrue(_exploration.TryFindLayer(corner, out ExploredLayer layer));
            Assert.AreEqual(new ExploredLayer("far"), layer);
        }
        Assert.IsFalse(_exploration.TryFindLayer(new(-7989, 0, -6500), out _));
        Assert.IsTrue(_exploration.TryFindLayer(new(60, 0, 20), out ExploredLayer last));
        Assert.AreEqual(new ExploredLayer("fields"), last);
        Assert.IsFalse(_exploration.TryFindLayer(new(9000, 0, 9000), out _));
    }

    [TestMethod]
    public void WhoeverIsLiftedInTheirSquareLooksAgain()
    {
        Start(new(10, 0, 10));
        Step(3);
        Put(new(10, 5, 10));
        Step(3);

        Assert.AreEqual(1, DegreeAt(25, 3));
    }

    [TestMethod]
    public void AHillIsSeenUpwardsAndDownwards()
    {
        _hasWall = false;
        _hill = new(0.2f);
        Start(new(20, 4, 10));
        Step(3);

        Assert.AreEqual((1, 1), (DegreeAt(37, 10, 7.4f), DegreeAt(3, 10, 0.6f)));
    }

    [TestMethod]
    public void TheChecksAreSpreadOverStepsAndNobodyInTheirSquareNeedsAny()
    {
        _options = _options with { ChecksPerStep = 10 };
        _hasWall = false;
        Start(new(10, 0, 10));
        EntityId other = _world.Create(Body(new(30, 0, 10)));
        _explorers.Add(other);
        int steps = 0;
        do
        {
            _hill.Asked = 0;
            Step(1);
            Assert.IsLessThanOrEqualTo(10, _hill.Asked);
        }
        while (_hill.Asked > 0 && ++steps < 500);

        Assert.IsTrue(steps is > 20 and < 500, $"{steps}");
        Assert.AreEqual((1, 1), (DegreeAt(1, 1), DegreeAt(39, 19)));
        _told.Clear();
        Put(new(10.5f, 0, 10.5f));
        Step(5);
        Assert.AreEqual(0, _hill.Asked);
        Assert.IsEmpty(_told);
    }

    [TestMethod]
    public void WhatIsUncoveredIsToldAndLastsInTheSaveOfAWaypoint()
    {
        _options = _options with { WholeWithinMeters = 3, NoneBeyondMeters = 5 };
        Start(new(5, 0, 5));
        Step(3);
        Assert.IsTrue(_told.TrueForAll(static one => one.Layer == Street && one.Squares.MaxX <= 5));
        byte[] seen = Read(Street);
        _told.Clear();

        _world.Request(_exploration.Uncover, new Uncover(_world.Entity, "town") { Floor = "cave" });
        Step(1);
        Assert.AreEqual(new AreaExplored(_world.Entity, Cave, _exploration.GetBounds(Cave)), _told.Single());
        Assert.AreEqual(1, DegreeAt(39, 19, -5));
        Assert.AreSequenceEqual(seen, Read(Street));

        WorldRecord record = WorldRecord.FromJson(WorldRecord.Take(_world, []).ToJson());
        _explorers.Clear();
        Take(record.CreateWorld(_schema));
        Assert.AreEqual(1, DegreeAt(39, 19, -5));
        Assert.AreSequenceEqual(seen, Read(Street));
    }

    [TestMethod]
    public void ACommandNamesARegionAndAFloorThatThereAre()
    {
        Start(new(5, 0, 5));
        Assert.IsNull(_setup.Commands.Check("uncover", ["town", "cave"]));
        Assert.IsNull(_setup.Commands.Check("uncover", ["fields"]));
        Assert.Contains("a region", _setup.Commands.Check("uncover", ["moon"]) ?? "");
        Assert.Contains("a floor", _setup.Commands.Check("uncover", ["town", "attic"]) ?? "");
        Assert.IsTrue(_world.Check(_exploration.Uncover, new Uncover(_world.Entity, "fields") { Floor = "cave" })?.IsMistake);
    }

    [TestMethod]
    public void AConditionAsksForThePlaceOfANameAndWhatIsNotThereCountsAsUnseen()
    {
        Start(new(10, 0, 10));
        Step(3);

        Assert.AreSequenceEqual([new("well")], _sayings.All.Where(one => one.When.Holds(new FactScope(_setup.Facts, _world.View))).Select(static one => one.Id));
    }

    [TestMethod]
    public void AConditionCannotAskForANameThatNothingHas()
    {
        _files["sayings/all.json"] = """[{ "id": "well", "when": "explored(wel) >= 1" }]""";

        Assert.Contains("'wel' is not a thing of a level or an arrival", Build().Single().ToString());
    }

    private float DegreeAt(float x, float z, float y = 0) => _exploration.GetDegree(_world.View, new(x, y, z));

    private byte[] Read(ExploredLayer layer)
    {
        SquareArea bounds = _exploration.GetBounds(layer);
        byte[] degrees = new byte[bounds.Width * bounds.Depth];
        _exploration.CopyDegrees(_world.View, layer, bounds, degrees);
        return degrees;
    }

    private static NewEntity Body(Vector3 place) => new() { Body = new CylinderShape(0.4f, 1.8f), Place = new(place) };

    private IReadOnlyList<ContentProblem> Build()
    {
        _setup = new(_files);
        _setup.Rules.AddVolumes(new VolumeOptions());
        _setup.Rules.AddMovement(new MovementOptions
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
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        _mechanisms = _setup.AddMechanisms();
        RegionMap map = _setup.AddPieces();
        _entities = _setup.AddEntities();
        Arrivals arrivals = _setup.AddArrivals(map);
        _exploration = _setup.AddExploration(map, _options with { Places = new NamedPlaces(_setup.AddLevels(_entities, pieces: map), arrivals) });
        _sayings = _setup.Content.AddDefinitions<Saying>("sayings");
        _setup.TryBuild(out _schema!, out IReadOnlyList<ContentProblem> problems);
        return problems;
    }

    private void Start(Vector3 hero)
    {
        IReadOnlyList<ContentProblem> problems = Build();
        Assert.IsEmpty(problems, string.Join('\n', problems));
        (WorldPhysics physics, INavigator? navigator) = MakeGround();
        Take(new World(_schema, ticksPerSecond: 10, seed: 1, navigator: navigator, physics: physics));
        _door = _hasWall ? _world.Create(_entities.Make(new DefinitionId("door"), new(new Vector3(20.2f, 0, 10)))) : default;
        _hero = _world.Create(Body(hero));
        _explorers.Add(_hero);
    }

    private (WorldPhysics Physics, INavigator? Navigator) MakeGround()
    {
        SolidObstacles solid = new(_hill);
        if (_hasWall)
        {
            solid.Set(1, new(new(0.4f, 3, 8), Quaternion.Identity), new(20.2f, 1.5f, 4));
            solid.Set(2, new(new(0.4f, 3, 8), Quaternion.Identity), new(20.2f, 1.5f, 16));
        }
        return (new WorldPhysics(solid), _hill.IsLevel ? null : new DotRecastNavigator(NavigationMesh.Build(
            new NavigationGeometry { Vertices = [new(0, 0, 0), new(0, 0, 20), new(40, 8, 20), new(40, 8, 0)], Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] },
            new NavigationMeshSettings())));
    }

    private void Take(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.Events.Listen<AreaExplored>(told => _told.Add(told.Event));
        _exploration.Begin(_world);
    }

    private void Put(Vector3 place) => _world.PutBodies([new(_hero, new NavigationPlace(place))]);

    private void Step(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }

    private void Load()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        (WorldPhysics physics, INavigator? navigator) = MakeGround();
        Take(World.Load(_schema, json.ToArray(), navigator: navigator, physics: physics));
        Assert.IsEmpty(_world.LoadProblems);
    }
}
