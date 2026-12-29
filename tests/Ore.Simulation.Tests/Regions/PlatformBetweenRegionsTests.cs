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
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Regions;

/// <summary>A lower floor that ends at 0 m on the X axis, and an upper one 6 m higher in a region of its own that begins at 3.7 m, with a lift between them.</summary>
[TestClass]
public sealed class PlatformBetweenRegionsTests : IDisposable
{
    private const int TicksPerSecond = 10;

    private static readonly NavigationMeshSettings Settings = new();

    private readonly MemoryContentFiles _files = new()
    {
        ["pieces/upper.json"] = """[{ "id": "hall", "min": [0, 5, -20], "max": [40, 12, 20] }]""",
        ["entities/none.json"] = "[]",
    };

    private readonly RegionOptions _options = new()
    {
        Awake = ReachShape.Round(10),
        KeptAwake = ReachShape.Round(12),
        Regions = new(ReachShape.Round(10), ReachShape.Round(15), KeptSeconds: 2, RecheckDistance: 0.5f),
    };

    private readonly DotRecastNavigator _navigator = new(Settings);
    private string _pieces = "";
    private string _stops = """{ "up": { "at": [1.85, 6, 4] } }""";
    private Dictionary<string, NavigationMesh> _ground = [];
    private RuleSchema _schema = null!;
    private RegionMap _map = null!;
    private Levels _levels = null!;
    private Mechanisms _mechanisms = null!;
    private World _world = null!;
    private WorldRegions? _regions;
    private bool _isUpperOnItsWay;

    [TestMethod]
    [DataRow(4)]
    [DataRow(12, DisplayName = "The whole shaft lies in the lower region too")]
    public void TheRegionAtTheOtherStopIsWantedAtOnceAndWhoeverArrivesBeforeItWalksOffWhenItComes(int top)
    {
        Assert.IsEmpty(Build(top));
        Assert.IsEmpty(_ground.Values.SelectMany(static mesh => mesh.UnjoinedStops));
        EntityId rider = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(-30, 0, 0)) });
        _world.Land();
        _regions!.AddSource(rider);
        Run(2);
        Assert.AreSequenceEqual(["lower"], _regions.WantedRegions);

        _isUpperOnItsWay = true;
        Walk(rider, new(1.85f, 0, 0));
        Assert.AreSequenceEqual(["lower", "upper"], _regions.WantedRegions.Order());
        Send("up");
        Run(3);
        SaveAndLoad();
        Run(3);
        Assert.AreEqual(0, Vector3.Distance(new(1.85f, 6, 4), PlaceOf(rider)), 0.2f, $"{PlaceOf(rider)}");

        _isUpperOnItsWay = false;
        Walk(rider, new(7, 6, 4));
        Run(4);
        Assert.AreSequenceEqual(["lower", "upper"], _navigator.Pieces.Order(), "the region of the lift stays while somebody is near its other stop");

        Walk(rider, new(30, 6, 4));
        Run(4);
        Assert.AreSequenceEqual(["upper"], _navigator.Pieces);
        Walk(rider, new(1.85f, 6, 4));
        Send("down");
        Run(3);
        Walk(rider, new(-8, 0, 0));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "They fall asleep on the way")]
    [DataRow(true, DisplayName = "They sleep before the lift is sent")]
    public void WhoRidesAsleepWakesForWhoeverComesNearWhereTheyAreNow(bool sleepsFirst)
    {
        Assert.IsEmpty(Build(top: 4));
        EntityId rider = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(1.85f, 0, 0)) });
        EntityId item = _world.Create(new NewEntity { Item = new NewItem(new NavigationPlace(new(2.5f, 0, 1))) });
        EntityId fire = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(Vector3.One), new Vector3(1, 0.5f, 1)) });
        _regions!.SetSource("party", new(1.85f, 0, -6));
        Run(1);
        Assert.IsTrue(_world.View.TryFind(new("lift"), out EntityId lift));
        if (!sleepsFirst)
        {
            Send("up");
        }
        _regions.SetSource("party", new(1.85f, 0, -18));
        Run(1);
        Assert.IsTrue(_world.View.IsAway(rider) && _world.View.IsAway(lift));
        if (sleepsFirst)
        {
            Send("up");
        }
        Run(3);
        Assert.IsTrue(_world.View.IsAway(rider) && _world.View.IsAway(lift));
        Assert.AreEqual(0, Vector3.Distance(new(1.85f, 6, 4), PlaceOf(rider)), 0.2f, $"{PlaceOf(rider)}");

        // Near the upper stop, and too far from the lower one, which lies 4 m farther along the ground.
        _regions.SetSource("party", new(3.85f, 6, 13));
        Run(2);
        Assert.IsFalse(_world.View.IsAway(lift));
        Assert.IsFalse(_world.View.IsAway(rider));
        Assert.IsFalse(_world.View.IsAway(item));
        Assert.IsFalse(_world.View.IsAway(fire));
        List<EntityId> found = [];
        _world.View.FindItemsNear(new(2.5f, 6, 5), 0.1f, found);
        Assert.AreSequenceEqual([item], found);
    }

    [TestMethod]
    public void AStopInNoPieceIsAProblemThatNamesIt()
    {
        _files["pieces/upper.json"] = """[{ "id": "hall", "min": [4, 5, -20], "max": [40, 12, 20] }]""";

        Assert.Contains("The stop 'up' of 'lift' lies in no piece", Assert.ContainsSingle(Build(top: 4)).Message);
    }

    [TestMethod]
    public void AStopThatNamesItsPieceKeepsARegionOutThatIsApartAndHoldsItToo()
    {
        _pieces = """, { "id": "gallery", "min": [0, 5.5, 0], "max": [8, 12, 20], "apart": ["upper"] }""";
        _files["pieces/upper.json"] = """[{ "id": "hall", "min": [0, 3, -20], "max": [40, 12, 20] }]""";

        Assert.Contains("The platform 'lift' joins 'lower' and 'upper', so both have to be there at once. Its stop 'up' names no 'piece'", Assert.ContainsSingle(Build(top: 4)).Message);

        // Between the cellar and the gallery only the hall holds whoever rides.
        _stops = """{ "up": { "at": [1.85, 6, 4], "piece": "gallery" } }""";
        Assert.AreEqual("lower", RideUp());
        Assert.AreSequenceEqual(["lower"], _navigator.Pieces);
    }

    [TestMethod]
    public void WhoeverRidesArrivesInTheRegionOfThePieceThatTheStopNames()
    {
        _files["pieces/upper.json"] = """[{ "id": "hall", "min": [0, 4, -20], "max": [40, 12, 20] }]""";
        _files["pieces/attic.json"] = """[{ "id": "eaves", "min": [0, 4, 0], "max": [8, 12, 20], "links": [{ "to": "cellar", "at": [-38, 0, 0] }] }]""";
        _stops = """{ "up": { "at": [1.85, 6, 4], "piece": "hall" } }""";

        Assert.AreEqual("upper", RideUp());
    }

    [TestMethod]
    [DataRow("""{ "up": { "at": [1.85, 6, 4], "piece": "cellar" } }""", "The stop 'up' of 'lift' lies outside its piece 'cellar'")]
    [DataRow("""{ "up": { "at": [1.85, 6, 4] }, "down": { "piece": "cellar" } }""", "The stop 'down' has a 'piece' and no 'at'")]
    [DataRow("""{ "up": { "at": [1.85, 6, 4], "piece": "hall" } }, "carries": false""", "carries nobody joins no regions")]
    public void APieceThatSaysNothingAtAStopIsAProblem(string stops, string message)
    {
        _stops = stops;

        Assert.Contains(message, Assert.ContainsSingle(Build(top: 4)).Message);
    }

    // The region of somebody who has come up on the lift.
    private string RideUp()
    {
        Assert.IsEmpty(Build(top: 4));
        EntityId rider = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(1.85f, 0, 0)) });
        _world.Land();
        _regions!.AddSource(rider);
        Run(1);
        Send("up");
        Run(3);
        Assert.AreEqual(0, Vector3.Distance(new(1.85f, 6, 4), PlaceOf(rider)), 0.2f, $"{PlaceOf(rider)}");
        Assert.IsTrue(_regions.TryGetRegion(rider, out string region));
        return region;
    }

    public void Dispose() => _regions?.Dispose();

    private IReadOnlyList<ContentProblem> Build(int top)
    {
        _files["pieces/lower.json"] = $$"""[{ "id": "cellar", "min": [-40, -1, -20], "max": [3.7, {{top}}, 20] }{{_pieces}}]""";
        _files["levels/lower.json"] = $$"""
            [{ "id": "lift", "volume": { "shape": { "kind": "box", "size": [3.5, 2.1, 3.5], "facing": 0 }, "offset": [0, 0.95, 0] }, "at": [1.85, 0, 0], "rules": {
                 "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"], "seconds": 2 },
                 "platform": { "rule": "things:platform", "stops": {{_stops}} } } }]
            """;
        GameSetup setup = new(_files);
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Rules.AddItems(new ItemOptions());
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
        _mechanisms = setup.AddMechanisms();
        _map = setup.AddPieces();
        _levels = setup.AddLevels(setup.AddEntities(), pieces: _map);
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return problems;
        }
        _schema = schema;
        _ground = NavigationMesh.BuildRegions(
            new Dictionary<string, NavigationGeometry>
            {
                ["lower"] = Floor(-40, 0, height: 0) with { Stops = _levels.FindStops("lower") },
                ["upper"] = Floor(3.7f, 40, height: 6),
            },
            Settings, _map.RegionsApart).ToDictionary(static mesh => mesh.Region);
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: _navigator) { ThrowsOnRuleError = true };
        _regions = new WorldRegions(_world, _map, _levels, _options);
        return problems;
    }

    private static NavigationGeometry Floor(float from, float to, float height) => new()
    {
        Vertices = [new(from, height, -20), new(from, height, 20), new(to, height, 20), new(to, height, -20)],
        Triangles = [0, 1, 2, 0, 2, 3],
        TriangleLayers = [1, 1],
    };

    private void Send(string position)
    {
        Assert.IsTrue(_world.View.TryFind(new("lift"), out EntityId lift));
        _world.Request(_mechanisms.Move, new(lift, position));
    }

    private Vector3 PlaceOf(EntityId body) => _world.View.GetPlace(body).Position;

    private void Walk(EntityId body, Vector3 to)
    {
        for (int tries = 0; tries < 20 && Vector3.Distance(to, PlaceOf(body)) > 0.5f; tries++)
        {
            _world.Attach(body, new Walk(new NavigationPlace(to), speed: 5) { AllowsPartialPath = true });
            Run(1);
        }
        Assert.AreEqual(0, Vector3.Distance(to, PlaceOf(body)), 0.5f, $"{PlaceOf(body)}");
    }

    private void Run(int seconds)
    {
        for (int step = 0; step < seconds * TicksPerSecond; step++)
        {
            _regions!.Update();
            foreach (string region in _regions.WantedRegions.Where(region => !_navigator.Pieces.Contains(region) && !(_isUpperOnItsWay && region == "upper")).ToList())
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

    private void SaveAndLoad()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream save = new();
        using (Utf8JsonWriter writer = new(save))
        {
            snapshot.Write(writer);
        }
        _regions!.Dispose();
        _world = World.Load(_schema, save.ToArray(), navigator: _navigator);
        _world.ThrowsOnRuleError = true;
        _regions = new WorldRegions(_world, _map, _levels, _options);
        foreach (string region in _regions.RegionsToBring.Where(_navigator.Pieces.Contains).ToList())
        {
            _regions.MarkLoaded(region);
        }
    }
}
