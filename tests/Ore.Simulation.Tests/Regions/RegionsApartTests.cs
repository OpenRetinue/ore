// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Tests.Regions;

/// <summary>A way that winds back over itself: from the cellar over stairs and a hall to a terrace, which lies 1.5 m above a corner of the cellar.</summary>
[TestClass]
public sealed class RegionsApartTests : IDisposable
{
    private const int TicksPerSecond = 10;

    private static readonly NavigationMeshSettings Settings = new();

    private static readonly Vector3 InCellar = new(4, 0, 6.5f), OnStairs = new(14, 0.4f, 4), InHall = new(26, 1.5f, 15), OnTerrace = new(4, 1.5f, 6.5f);

    private readonly MemoryContentFiles _files = new()
    {
        ["pieces/cellar.json"] = """[{ "id": "vault", "min": [0, -1, 0], "max": [12, 1.2, 8], "links": [{ "to": "steps", "at": [12, 0, 4] }], "apart": ["terrace"] }]""",
        ["pieces/stairs.json"] = """[{ "id": "steps", "min": [12, -1, 0], "max": [20, 5, 8], "links": [{ "to": "nave", "at": [20, 1.5, 4] }] }]""",
        ["pieces/hall.json"] = """[{ "id": "nave", "min": [20, 1, 0], "max": [28, 5, 20], "links": [{ "to": "roof", "at": [20, 1.5, 15] }] }]""",
        ["pieces/terrace.json"] = """[{ "id": "roof", "min": [0, 1.3, 5], "max": [20, 5, 20] }]""",
        ["arrivals/terrace.json"] = """[{ "id": "roof_foot", "at": [4, 1.5, 15] }]""",
    };

    private readonly Dictionary<string, NavigationMesh> _ground;
    private readonly RuleSchema _schema;
    private readonly RegionMap _map;
    private readonly Levels _levels;
    private readonly Arrivals _arrivals;
    private readonly RegionOptions _options = new()
    {
        Awake = ReachShape.Round(30),
        Regions = new(ReachShape.Round(30), ReachShape.Round(40), KeptSeconds: 5, RecheckDistance: 0.5f),
    };

    private readonly DotRecastNavigator _navigator = new(Settings);
    private readonly List<string> _changes = [];
    private World _world;
    private WorldRegions _regions;
    private Journeys? _journeys;

    public RegionsApartTests()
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
        _map = setup.AddPieces();
        _arrivals = setup.AddArrivals(_map);
        setup.Rules.AddVolumes(new Simulation.Volumes.VolumeOptions());
        _files["levels/hall.json"] = """[{ "id": "bench", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "at": [26, 1.5, 2] }]""";
        _levels = setup.AddLevels(pieces: _map);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        _schema = schema!;
        _ground = NavigationMesh.BuildRegions(
            new Dictionary<string, NavigationGeometry>
            {
                ["cellar"] = Floor((0, 12, 0, 8, 0, 0)),
                ["stairs"] = Floor((12, 20, 0, 8, 0, 1.5f)),
                ["hall"] = Floor((20, 28, 0, 20, 1.5f, 1.5f)),
                ["terrace"] = Floor((0, 20, 10, 20, 1.5f, 1.5f), (0, 8, 5, 10, 1.5f, 1.5f)),
            }, Settings, _map.RegionsApart).ToDictionary(static mesh => mesh.Region);
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: _navigator, avoidance: new DotRecastAvoidance(1f / TicksPerSecond)) { ThrowsOnRuleError = true };
        _regions = new WorldRegions(_world, _map, _levels, _options);
    }

    [TestMethod]
    public void SomebodyWalksOverWhereTheyWereAndBackWithASaveInBetween()
    {
        EntityId walker = Create(InCellar);
        _regions.AddSource(walker);
        Run(2);
        Assert.AreSequenceEqual(["cellar", "hall", "stairs"], _navigator.Pieces.Order());
        SaveAndLoad();
        Assert.AreSequenceEqual(["cellar", "hall", "stairs"], _navigator.Pieces.Order());

        Walk(walker, InHall);
        SaveAndLoad();
        Walk(walker, OnTerrace);
        Assert.IsTrue(_regions.TryGetRegion(walker, out string region) && region == "terrace");
        Walk(walker, InHall);
        // As long as the terrace is there, a place in the cellar below it is one on the terrace.
        Walk(walker, OnStairs);
        Walk(walker, InCellar);

        Assert.AreSequenceEqual(["+cellar", "-cellar", "+terrace", "-terrace", "+cellar"], _changes.Where(static change => change[1..] is "cellar" or "terrace"));
    }

    [TestMethod]
    public void WhoeverStaysBehindHoldsTheirRegionOnlyWhileTheyAreASource()
    {
        EntityId walker = Create(InCellar);
        EntityId companion = Create(new(2, 0, 2));
        _regions.AddSource(walker);
        _regions.AddSource(companion);
        Run(2);

        Walk(walker, InHall);
        Run(10);

        Assert.DoesNotContain("terrace", _navigator.Pieces);
        RegionStatus status = _regions.GetStatus("terrace");
        Assert.IsFalse(status.IsWanted);
        Assert.AreEqual("cellar", status.WaitsFor);
        List<EntityId> who = [];
        List<string> places = [];
        _regions.FindSourcesKeeping("cellar", who, places);
        Assert.AreSequenceEqual([companion], who);
        Assert.IsEmpty(places);
        _journeys = new Journeys(_world, _regions, _arrivals, new JourneyOptions());
        Assert.IsFalse(_journeys.TryBegin(walker, new("roof_foot"), out Refusal? why));
        Assert.AreEqual((new DefinitionId("regions:held"), companion), (why!.Kind, why.About));

        // As a game does with whoever falls.
        _regions.RemoveSource(companion);
        Assert.IsTrue(_journeys.TryBegin(walker, new("roof_foot"), out why), why?.Reason);
        RunUntil(() => !_journeys.IsTravelling, seconds: 10);

        Assert.IsFalse(_journeys.IsTravelling);
        Assert.Contains("terrace", _navigator.Pieces);
        Assert.IsNull(_regions.GetStatus("terrace").WaitsFor);
        Assert.IsTrue(_world.View.Exists(companion) && _world.View.IsAway(companion));

        Walk(walker, InHall);
        Walk(walker, OnStairs);
        Run(2);
        Assert.Contains("cellar", _navigator.Pieces);
        Assert.IsFalse(_world.View.IsAway(companion));
        Assert.AreEqual(0, Vector3.Distance(new(2, 0, 2), _world.View.GetPlace(companion).Position), 0.2f);
    }

    // From the cellar, with the one who travels still counted there until the ground of the arrival has come.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AJourneyLeadsToARegionThatIsApartFromTheOneThatIsLeft(bool keepsWhatIsAround)
    {
        EntityId walker = Create(InCellar);
        _regions.AddSource(walker);
        if (keepsWhatIsAround)
        {
            _world.Attach(walker, new KeepsAwake());
        }
        Run(2);
        _journeys = new Journeys(_world, _regions, _arrivals, new JourneyOptions());

        Assert.IsTrue(_journeys.TryBegin(walker, new("roof_foot"), out Refusal? why), why?.Reason);
        RunUntil(() => !_journeys.IsTravelling, seconds: 10);

        Assert.IsFalse(_journeys.IsTravelling);
        Assert.IsTrue(_regions.TryGetRegion(walker, out string region) && region == "terrace");
    }

    [TestMethod]
    public void ASceneInTheRegionThatShouldGoKeepsTheOtherWaiting()
    {
        EntityId walker = Create(InCellar);
        _regions.AddSource(walker);
        Run(2);
        _needed = "cellar";

        Walk(walker, InHall);
        Run(1);
        Assert.Contains("cellar", _navigator.Pieces);
        Assert.AreEqual("cellar", _regions.GetStatus("terrace").WaitsFor);

        _needed = null;
        Run(1);
        Assert.Contains("terrace", _navigator.Pieces);
    }

    private string? _needed;

    public void Dispose()
    {
        _journeys?.Dispose();
        _regions.Dispose();
    }

    private static readonly int[] TwoTriangles = [0, 1, 2, 0, 2, 3];

    private static NavigationGeometry Floor(params (float West, float East, float North, float South, float Low, float High)[] quads) => new()
    {
        Vertices = [.. quads.SelectMany(static quad => new Vector3[]
        {
            new(quad.West, quad.Low, quad.North), new(quad.West, quad.Low, quad.South), new(quad.East, quad.High, quad.South), new(quad.East, quad.High, quad.North),
        })],
        Triangles = [.. quads.SelectMany(static (_, index) => TwoTriangles.Select(corner => corner + (index * 4)))],
        TriangleLayers = [.. quads.SelectMany(static _ => new uint[] { 1, 1 })],
    };

    private EntityId Create(Vector3 at)
    {
        EntityId who = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(at) });
        _world.Land();
        return who;
    }

    private void Walk(EntityId who, Vector3 to)
    {
        _world.Attach(who, new Walk(new NavigationPlace(to), speed: 4) { AllowsPartialPath = true });
        Run(0.2f);
        RunUntil(() => !_world.View.TryGetWalk(who, out _), seconds: 30);
        Assert.AreEqual(0, Vector3.Distance(to, _world.View.GetPlace(who).Position), 0.5f);
    }

    private void Run(float seconds) => RunUntil(static () => false, seconds);

    // As a host does: the ground that the regions want comes, and what they let go goes, between steps.
    private void RunUntil(Func<bool> isDone, float seconds)
    {
        for (int step = 0; step < seconds * TicksPerSecond && !isDone(); step++)
        {
            _regions.Update();
            _journeys?.Update();
            foreach (string region in _regions.WantedRegions.Where(region => !_navigator.Pieces.Contains(region)).ToList())
            {
                _world.ChangeGround(() => _navigator.Add(_ground[region]));
                _regions.MarkLoaded(region);
                _changes.Add($"+{region}");
            }
            while (_regions.TryLetGo(region => region == _needed, out string gone))
            {
                _world.ChangeGround(() => _navigator.Remove(gone));
                _changes.Add($"-{gone}");
            }
            _world.Step();
            _world.Events.Deliver();
        }
    }

    // The ground stays with the host, which brings it again for a world it loads.
    private void SaveAndLoad()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream save = new();
        using (Utf8JsonWriter writer = new(save))
        {
            snapshot.Write(writer);
        }
        _regions.Dispose();
        _world = World.Load(_schema, save.ToArray(), navigator: _navigator, avoidance: new DotRecastAvoidance(1f / TicksPerSecond));
        _world.ThrowsOnRuleError = true;
        _regions = new WorldRegions(_world, _map, _levels, _options);
        foreach (string region in _regions.RegionsToBring.ToList())
        {
            _regions.MarkLoaded(region);
        }
        Run(1);
    }
}
