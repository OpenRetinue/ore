// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.AI;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Narrative.Quests;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Presentation.Maps;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Exploration;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Narrative.Tests.ProgrammingPages;

/// <summary>The map of docs/programming/maps.md: a hall with a loft above it, and a cellar behind an exit.</summary>
[TestClass]
public sealed class MapMarkersTests : IDisposable
{
    private readonly Life _life;
    private readonly Awareness _awareness;
    private readonly ExploredRegions _explored;
    private readonly QuestLog _log;
    private readonly RegionWays _ways;
    private readonly World _world;
    private readonly WorldRegions _regions;
    private readonly EntityId _party;
    private readonly EntityId _ana;

    public MapMarkersTests()
    {
        const string Box = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [1, 1, 1], \"facing\": 0 } }";
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 40 }]""",
            ["entities/all.json"] = "[]",
            ["pieces/west.json"] = """
                [{ "id": "hall", "min": [0, 0, 0], "max": [60, 4, 8] },
                 { "id": "loft", "min": [0, 4, 0], "max": [60, 8, 8], "floor": "loft" }]
                """,
            ["pieces/cellar.json"] = """[{ "id": "vault", "min": [100, 0, 0], "max": [116, 6, 8] }]""",
            ["arrivals/cellar.json"] = """[{ "id": "cellar_foot", "at": [104, 0, 4] }]""",
            ["levels/west.json"] = $$"""
                [{ "id": "stairs", {{Box}}, "at": [30, 0, 4], "rules": { "exit": { "rule": "regions:exit", "to": "cellar_foot", "when": "enter" } } },
                 { "id": "well", {{Box}}, "at": [5, 0, 6] }]
                """,
            ["levels/cellar.json"] = $$"""[{ "id": "chest", {{Box}}, "at": [110, 0, 4] }]""",
            ["quests/all.json"] = """
                [{ "id": "treasure", "startsWhen": true, "tasks": [{ "id": "open", "when": "1 > 2", "at": ["chest"] }], "outcomes": [{ "id": "rich", "after": ["open"] }] }]
                """,
        });
        _life = setup.Rules.AddLife(setup.AddAttributes().AsValue<FullLife>("max_life", question => question.Of));
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Rules.AddGroups(new GroupOptions());
        setup.AddHiding();
        _awareness = setup.Rules.AddAwareness(new AwarenessOptions { Life = _life, CanNotice = static (_, _, _) => true });
        RegionMap map = setup.AddPieces();
        Arrivals arrivals = setup.AddArrivals(map);
        _explored = setup.AddExploration(map, new ExplorationOptions { FindExplorers = (_, found) => found.Add(_ana) });
        Levels levels = setup.AddLevels(setup.AddEntities(), pieces: map);
        _log = setup.AddQuests(new QuestOptions { Places = new NamedPlaces(levels, arrivals) });
        _ways = new RegionWays(map, levels, arrivals);
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));

        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        _regions = new WorldRegions(_world, map, levels, new RegionOptions
        {
            Awake = ReachShape.Round(100),
            Regions = new(ReachShape.Round(4), ReachShape.Round(6), KeptSeconds: 2, RecheckDistance: 0.5f),
        });
        _regions.SetSource("start", new Vector3(2, 0, 2));
        _party = _world.Create(new NewEntity { IsGroup = true });
        _ana = Create(new(2, 0, 2), isInParty: true, new Sight(20));
        _explored.Begin(_world);
        QuestLog.Begin(_world);
    }

    public void Dispose() => _regions.Dispose();

    [TestMethod]
    [DoNotParallelize]
    public void AMapShowsTheFriendsOnItsFloorTheEnemiesThatWereSeenAndTheWayToAQuest()
    {
        EntityId ben = Create(new(4, 0, 2), isInParty: true, new Sight(20));
        Create(new(4, 4, 2), isInParty: true);
        EntityId wolf = Create(new(8, 0, 2), isInParty: false);
        _world.Attach(Create(new(6, 0, 2), isInParty: false), new Hidden());
        Step();
        (ExploredRegions explored, Awareness awareness, QuestLog log, RegionWays ways) = (_explored, _awareness, _log, _ways);

        DefinitionId friend = new("friend"), enemy = new("enemy"), goal = new("goal");
        MapMarkers map = new(
        [
            new NearMarkers((view, who, other) => AreTogether(view, who, other) && AreOnOneFloor(view, who, other) ? friend : default),
            new KnownMarkers(awareness, FindParty, (view, who, known) => AreTogether(view, who, known.Other) ? default : enemy),
            new QuestMarkers(log, (view, who, place) => goal, ways),
        ]);

        List<MapMarker> before = Find(map);
        Assert.AreSequenceEqual(["friend 2 0 2", "friend 4 0 2", "enemy 8 0 2", "goal 110 0 4 by 30 0 4"], before.Select(Tell));

        // Out of sight of both. The region of the quest comes.
        _world.PutBodies([new BodyPlacement(wolf, new NavigationPlace(new(50, 0, 2))), new BodyPlacement(ben, new NavigationPlace(new(3, 0, 2)))]);
        _regions.SetSource("cellar", new Vector3(104, 0, 4));
        Step();
        List<MapMarker> after = Find(map);
        Assert.AreSequenceEqual(["friend 2 0 2", "friend 3 0 2", "enemy 8 0 2 remembered", "goal 110 0 4 by 30 0 4"], after.Select(Tell));
        Assert.AreNotEqual(default, after[3].Who);
        Assert.AreSequenceEqual(before.Select(static marker => marker.Key), after.Select(static marker => marker.Key), "each is still the same");

        MapFocus focus = new(_ana, new(2, 0, 2), Radius: 40);
        Assert.AreEqual(0, Allocations.WhenWarm(() => map.Find(_world.View, focus, after)));

        bool AreOnOneFloor(WorldView view, EntityId one, EntityId other) =>
            explored.TryFindLayer(view.GetPlace(one).Position, out ExploredLayer floor)
            && explored.TryFindLayer(view.GetPlace(other).Position, out ExploredLayer otherFloor) && floor == otherFloor;

        void FindParty(WorldView view, EntityId who, List<EntityId> found)
        {
            if (view.TryGetGroup(who, out EntityId party))
            {
                view.FindMembers(party, found);
            }
        }
    }

    [TestMethod]
    public void AMarkerIsDrawnOnTheMapOrAtItsEdge()
    {
        Step();
        MapMarkers map = new([new QuestMarkers(_log, static (_, _, _) => new("goal"), _ways)]);
        MapFrame frame = MapFrame.Round(100);
        (float facingOfCamera, float pixelsPerMeter) = (MathF.PI / 2, 10);
        MapFocus focus = new(_ana, _world.View.GetPlace(_ana).Position, Radius: 40);
        List<MapMarker> markers = [];
        List<(MapMarker Marker, MapSpot Spot)> drawn = [];
        void Draw(MapMarker marker, MapSpot spot) => drawn.Add((marker, spot));
        WorldView view = _world.View;

        map.Find(view, focus, markers);
        MapProjection projection = new(focus.Middle, facingOfCamera, pixelsPerMeter);
        foreach (MapMarker marker in markers)
        {
            Draw(marker, frame.Place(projection.ToMap(marker.WalkTo ?? marker.At)));
        }

        // The stairs lie almost straight ahead.
        MapSpot spot = Assert.ContainsSingle(drawn).Spot;
        Assert.IsTrue(spot.IsOutside);
        Assert.AreEqual(MathF.Atan2(2, 28), spot.Direction, 0.001f);
    }

    [TestMethod]
    public void UnexploredGroundKeepsItsThingsToItself()
    {
        MapMarkerSource things = new NearMarkers(static (view, _, what) => view.TryGetName(what, out DefinitionId name) ? name : default) { ShowsVolumes = true, LeastExplored = 0.5f };
        MapMarkers map = new([things], _explored);
        Step();

        Assert.AreSequenceEqual(["well 5 0 6"], Find(map).Select(Tell), "the stairs are too far away to be seen");
        Assert.ThrowsExactly<ArgumentException>(() => new MapMarkers([things]));
    }

    private static bool AreTogether(WorldView view, EntityId one, EntityId other) =>
        view.TryGetGroup(one, out EntityId group) && view.TryGetGroup(other, out EntityId others) && group == others;

    private static string Tell(MapMarker marker) =>
        $"{marker.Kind} {Tell(marker.At)}{(marker.IsRemembered ? " remembered" : "")}{(marker.WalkTo is { } first ? $" by {Tell(first)}" : "")}";

    private static string Tell(Vector3 at) => FormattableString.Invariant($"{at.X:0} {at.Y:0} {at.Z:0}");

    private List<MapMarker> Find(MapMarkers map)
    {
        List<MapMarker> found = [];
        map.Find(_world.View, new MapFocus(_ana, new(2, 0, 2), Radius: 40), found);
        return found;
    }

    private EntityId Create(Vector3 at, bool isInParty, params RuleParameters[] rules)
    {
        EntityId who = _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new(at), Rules = rules });
        if (isInParty)
        {
            _world.Attach(who, new Member(_party));
        }
        return who;
    }

    // Longer than from one look to the next.
    private void Step()
    {
        for (int step = 0; step < 10; step++)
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
