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

[TestClass]
public sealed class RegionWalkTests : IDisposable
{
    private const int TicksPerSecond = 10;

    private static readonly NavigationMeshSettings Settings = new();

    private readonly MemoryContentFiles _files = new()
    {
        ["pieces/west.json"] = """[{ "id": "hall", "min": [0, -1, 0], "max": [32, 6, 8], "links": [{ "to": "field", "at": [32, 0, 4] }] }]""",
        ["pieces/east.json"] = """[{ "id": "field", "min": [32, -1, 0], "max": [64, 6, 8] }]""",
    };

    private readonly Dictionary<string, NavigationMesh> _ground;
    private readonly RuleSchema _schema;
    private readonly RegionMap _map;
    private readonly Levels _levels;
    private readonly RegionOptions _options = new()
    {
        Awake = ReachShape.Round(6),
        KeptAwake = ReachShape.Round(8),
        Regions = new(ReachShape.Round(10), ReachShape.Round(15), KeptSeconds: 2, RecheckDistance: 0.5f),
    };

    private DotRecastNavigator _navigator = new(Settings);
    private World _world;
    private WorldRegions _regions;

    public RegionWalkTests()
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
        _levels = setup.AddLevels();
        _files["levels/west.json"] = """[{ "id": "bench", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "at": [2, 0, 2] }]""";
        setup.Rules.AddVolumes(new Simulation.Volumes.VolumeOptions());
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        _schema = schema!;
        _ground = NavigationMesh.BuildRegions(
            new Dictionary<string, NavigationGeometry> { ["west"] = Floor(0, 32), ["east"] = Floor(32, 64) }, Settings).ToDictionary(static mesh => mesh.Region);
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: _navigator, avoidance: new DotRecastAvoidance(1f / TicksPerSecond));
        _regions = new WorldRegions(_world, _map, _levels, _options);
    }

    [TestMethod]
    public void SomebodyWalksIntoTheNextRegionAndTheOneBehindIsLetGoAndSavesGoOnOnEitherSide()
    {
        EntityId walker = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(4, 0, 4)) });
        _world.Land();
        _regions.AddSource(walker);
        _world.Attach(walker, new Walk(new NavigationPlace(new(60, 0, 4)), speed: 3) { AllowsPartialPath = true });
        Run(2);
        Assert.AreSequenceEqual(["west"], _navigator.Pieces);
        SaveAndLoad();

        RunUntil(() => _world.View.GetPlace(walker).Position.X > 40, seconds: 30);
        SaveAndLoad();
        RunUntil(() => !_world.View.TryGetWalk(walker, out _), seconds: 20);

        Assert.AreEqual(60, _world.View.GetPlace(walker).Position.X, 0.5f);
        Run(3);
        Assert.AreSequenceEqual(["east"], _navigator.Pieces);
        Assert.IsTrue(_world.View.TryFind(new("bench"), out EntityId bench) && _world.View.IsAway(bench));
    }

    [TestMethod]
    public void APartialWalkSavedBeforeTheGroundAheadCameFindsItWhenItComesAfterALoad()
    {
        _world.ChangeGround(() => _navigator.Add(_ground["west"]));
        EntityId walker = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new(4, 0, 4)) });
        _world.Attach(walker, new Walk(new NavigationPlace(new(60, 0, 4)), speed: 3) { AllowsPartialPath = true });
        for (int step = 0; step < 5; step++)
        {
            _world.Step();
        }
        SaveAndLoad();

        _world.ChangeGround(() => _navigator.Add(_ground["east"]));
        for (int step = 0; step < 300 && _world.View.TryGetWalk(walker, out _); step++)
        {
            _world.Step();
        }

        Assert.AreEqual(60, _world.View.GetPlace(walker).Position.X, 0.5f);
    }

    public void Dispose() => _regions.Dispose();

    private static NavigationGeometry Floor(float from, float to)
    {
        Vector3[] vertices = [new(from, 0, 0), new(from, 0, 8), new(to, 0, 8), new(to, 0, 0)];
        return new() { Vertices = vertices, Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] };
    }

    private void Run(float seconds) => RunUntil(static () => false, seconds);

    // As a host does: the ground that the regions want comes, and what they let go goes, between steps.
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
    }
}
