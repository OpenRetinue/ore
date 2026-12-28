// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Tests.Regions;

[TestClass]
public sealed class RegionOfSomebodyTests : IDisposable
{
    // A bridge crosses a road and is joined to it nowhere. The mine lies below the road and reaches a little into it. The road goes on to the town, over which a tower stands
    // that has a higher floor and is joined to nothing.
    private readonly MemoryContentFiles _files = new()
    {
        ["pieces/road.json"] = """[{ "id": "road", "min": [0, 0, 0], "max": [40, 20, 8], "links": [{ "to": "gate", "at": [40, 0, 4] }] }]""",
        ["pieces/bridge.json"] = """[{ "id": "bridge", "min": [16, 5, -10], "max": [24, 12, 18] }]""",
        ["pieces/mine.json"] = """[{ "id": "mine", "min": [0, -10, -20], "max": [10, 1, 8] }]""",
        ["pieces/town.json"] = """[{ "id": "gate", "min": [39, -2, 0], "max": [60, 10, 8] }]""",
        ["pieces/tower.json"] = """[{ "id": "tower", "min": [41, -1, 0], "max": [60, 10, 8] }]""",
        ["arrivals/mine.json"] = """[{ "id": "shaft", "at": [5, 0.5, 4] }]""",
        ["levels/road.json"] = """[{ "id": "post", "what": "post", "at": [20, 6, 4] }]""",
        ["entities/all.json"] = """[{ "id": "post", "body": { "radius": 0.2, "height": 1 } }]""",
    };

    private readonly List<string> _entered = [];
    private readonly RuleSchema _schema;
    private readonly RegionMap _map;
    private readonly Levels _levels;
    private readonly Arrivals _arrivals;
    private World _world;
    private WorldRegions _regions;
    private Journeys _journeys;
    private readonly EntityId _hero;

    public RegionOfSomebodyTests()
    {
        GameSetup setup = new(_files);
        setup.Rules.AddMovement(new MovementOptions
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
        _map = setup.AddPieces();
        _arrivals = setup.AddArrivals(_map);
        _levels = setup.AddLevels(setup.AddEntities(), pieces: _map);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
        Take(new World(schema, ticksPerSecond: 10, seed: 1));
        _hero = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new Vector3(20, 0, 4)) });
        _world.Step();
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    public void SomebodyStaysInTheirRegionWhereAnotherOneHoldsThePlaceToo(bool isSource, bool isSaved)
    {
        Follow(isSource);

        // Under the bridge, up a ladder to its height, and over the edge.
        Go("road", new(20, 0, 4), new(20, 6, 4));
        Go("bridge", new(20, 6, -4), new(20, 6, 4), new(20, 6, 14));
        // Off the bridge in the air, where there is no piece, and down on the road.
        Go("bridge", new(28, 6, 12), new(20, 3, -4));
        Go("road", new(28, 0, 4), new(5, 0.5f, 4));
        Go("mine", new(5, -3, 4), new(5, 0.5f, 4));
        // Out of the mine at the far end of the road, which holds the place alone, and to where the town begins.
        Go("road", new(30, 0, 4), new(39.5f, 0, 4));
        Go("town", new(45, 0, 4), new(39.5f, 0, 4));

        Assert.AreSequenceEqual([">road", "road>bridge", "bridge>road", "road>mine", "mine>road", "road>town"], _entered);

        void Go(string region, params Vector3[] places)
        {
            foreach (Vector3 place in places)
            {
                _world.PutBodies([new BodyPlacement(_hero, new NavigationPlace(place))]);
                Run(1);
                Assert.IsTrue(_regions.TryGetRegion(_hero, out string found));
                Assert.AreEqual(region, found, $"at {place}");
                if (isSource)
                {
                    Assert.IsTrue(_regions.GetStatus(region) is { IsLoaded: true, IsKept: true }, $"at {place}");
                }
                if (isSaved)
                {
                    SaveAndLoad();
                    Assert.IsTrue(_regions.TryGetRegion(_hero, out found));
                    Assert.AreEqual(region, found, $"after a load at {place}");
                }
            }
        }
    }

    [TestMethod]
    public void WhatStandsWhereAHigherRegionIsNotLoadedIsAwakeBesideASource()
    {
        // At the height of the bridge, whose box holds them too and which nothing brings.
        EntityId wolf = _world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(new Vector3(20, 6, 3)) });
        Follow(isSource: true);
        Put(new(20, 0, 4), "road");
        Put(new(20, 6, 4.5f), "road");
        Run(3);

        Assert.IsFalse(_regions.IsLoaded("bridge"));
        Assert.IsFalse(_world.View.IsAway(wolf));
        Assert.IsTrue(_world.View.TryFind(new("post"), out EntityId post));
        Assert.IsFalse(_world.View.IsAway(post));
    }

    [TestMethod]
    public void AJourneyLeadsToItsRegionAlsoWhereTheOneLeftHoldsThePlace()
    {
        Follow(isSource: true);
        Put(new(30, 0, 4), "road");

        Assert.IsTrue(_journeys.TryBegin(_hero, new("shaft"), out Refusal? why), why?.Reason);
        Run(8);

        Assert.IsFalse(_journeys.IsTravelling);
        Assert.IsTrue(_regions.TryGetRegion(_hero, out string region));
        Assert.AreEqual("mine", region);
        Assert.AreSequenceEqual([">road", "road>mine"], _entered);
    }

    public void Dispose()
    {
        _journeys.Dispose();
        _regions.Dispose();
    }

    private void Follow(bool isSource)
    {
        if (isSource)
        {
            _regions.AddSource(_hero);
        }
        else
        {
            _regions.Follow(_hero);
        }
    }

    private void Put(Vector3 at, string region)
    {
        _world.PutBodies([new BodyPlacement(_hero, new NavigationPlace(at))]);
        Run(1);
        Assert.IsTrue(_regions.TryGetRegion(_hero, out string found));
        Assert.AreEqual(region, found);
    }

    // As a host does, which brings each region at once.
    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
            _regions.Update();
            foreach (string wanted in _regions.WantedRegions.Concat(_regions.RegionsToBring).Where(region => !_regions.IsLoaded(region)).ToList())
            {
                _regions.MarkLoaded(wanted);
            }
            while (_regions.TryLetGo(static _ => false, out _))
            {
            }
            _journeys.Update();
            _world.Events.Deliver();
        }
    }

    private void SaveAndLoad()
    {
        // Whoever is no source falls asleep, which has to land first.
        _world.Land();
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        Dispose();
        Take(World.Load(_schema, json.ToArray()));
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_world), nameof(_regions), nameof(_journeys))]
    private void Take(World world)
    {
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.Events.Listen<RegionEntered>(told => _entered.Add($"{told.Event.From}>{told.Event.To}"));
        InterestSettings reach = new(ReachShape.Round(2), ReachShape.Round(3), KeptSeconds: 0.1f, RecheckDistance: 0.5f);
        _regions = new WorldRegions(_world, _map, _levels, new RegionOptions { Awake = reach.Loaded, Regions = reach });
        _journeys = new Journeys(_world, _regions, _arrivals, new JourneyOptions());
    }
}
