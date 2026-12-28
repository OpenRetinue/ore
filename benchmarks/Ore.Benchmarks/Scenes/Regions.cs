// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Bepu;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Benchmarks.Scenes;

/// <summary>A few people who walk from region to region, so that ground and those near them wake and fall asleep, among others who
/// wander in each region and are now and then hurt by one who passes.</summary>
public sealed class Regions : IRegionScene
{
    private const int RegionCount = 4;
    private const float Width = 32;
    private const float Depth = 16;
    private const int Travellers = 3;
    private const int ActionEverySteps = 30;
    private const string Box = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [1, 1, 1], \"facing\": 0 } }";

    private readonly BepuSpatialIndexProvider _indexes;
    private readonly DotRecastNavigator _navigator;
    private readonly Dictionary<string, NavigationMesh> _ground;
    private readonly WorldRegions _regions;
    private readonly Life _life;
    private readonly Random _random;
    private readonly List<EntityId> _people = [];
    private readonly List<string> _wanted = [];
    private int _turn;

    private Regions(World world, BepuSpatialIndexProvider indexes, DotRecastNavigator navigator, Dictionary<string, NavigationMesh> ground,
        WorldRegions regions, RegionUpdates updates, Life life, int seed)
    {
        World = world;
        _indexes = indexes;
        _navigator = navigator;
        _ground = ground;
        _regions = regions;
        Updates = updates;
        _life = life;
        _random = new Random(seed);
    }

    public World World { get; }

    public RegionUpdates Updates { get; }

    public IReadOnlyList<EntityId> People => _people;

    /// <param name="people">How many people there are, three of whom travel.</param>
    /// <param name="seed">The seed of the layout and of what happens.</param>
    /// <param name="postsInARegion">How many things the levels place in each region.</param>
    /// <param name="reach">How near something wakes, in metres.</param>
    public static Regions Create(int people, int seed = 1, int postsInARegion = 4, float reach = 6)
    {
        Random layout = new(seed);
        MemoryContentFiles files = new();
        for (int region = 0; region < RegionCount; region++)
        {
            float from = region * Width;
            string link = region + 1 < RegionCount ? $$""", "links": [{ "to": "r{{region + 1}}a", "at": [{{from + Width}}, 0, {{Depth / 2}}] }]""" : "";
            files[$"pieces/r{region}.json"] = $$"""
                [{ "id": "r{{region}}a", "min": [{{from}}, -1, 0], "max": [{{from + Width / 2}}, 6, {{Depth}}], "links": [{ "to": "r{{region}}b", "at": [{{from + Width / 2}}, 0, {{Depth / 2}}] }] },
                 { "id": "r{{region}}b", "min": [{{from + Width / 2}}, -1, 0], "max": [{{from + Width}}, 6, {{Depth}}]{{link}} }]
                """;
            List<string> posts = [];
            for (int post = 0; post < postsInARegion; post++)
            {
                Vector3 at = Somewhere(layout, region);
                posts.Add($$"""{ "id": "post_{{region}}_{{post}}", {{Box}}, "at": [{{at.X}}, 0, {{at.Z}}] }""");
            }
            files[$"levels/r{region}.json"] = "[" + string.Join(",", posts) + "]";
        }
        GameSetup setup = new(files);
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddMovement(SceneParts.Movement);
        rules.AddVolumes(new VolumeOptions());
        Life life = rules.AddLife(new StandardLife());
        RegionMap map = setup.AddPieces();
        Levels levels = setup.AddLevels(pieces: map);
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems) || schema is null)
        {
            throw new InvalidOperationException("The content of the regions has problems: " + string.Join(" ", problems));
        }
        Dictionary<string, NavigationGeometry> geometry = [];
        for (int region = 0; region < RegionCount; region++)
        {
            float from = region * Width;
            geometry[$"r{region}"] = new()
            {
                Vertices = [new(from, 0, 0), new(from, 0, Depth), new(from + Width, 0, Depth), new(from + Width, 0, 0)],
                Triangles = [0, 1, 2, 0, 2, 3],
                TriangleLayers = [1, 1],
            };
        }
        NavigationMeshSettings settings = new();
        Dictionary<string, NavigationMesh> ground = NavigationMesh.BuildRegions(geometry, settings).ToDictionary(static mesh => mesh.Region);
        BepuSpatialIndexProvider indexes = new();
        DotRecastNavigator navigator = new(settings);
        World world = new(schema, SceneParts.TicksPerSecond, (ulong)seed, navigator: navigator, physics: new(SpatialIndexes: indexes));
        RegionOptions options = new()
        {
            Awake = ReachShape.Round(reach),
            KeptAwake = ReachShape.Round(reach + 2),
            Regions = new(ReachShape.Round(reach + 6), ReachShape.Round(reach + 10), KeptSeconds: 2, RecheckDistance: 0.5f),
        };
        RegionUpdates updates = new();
        WorldRegions regions = new(world, map, levels, updates.Watch(options));
        Regions scene = new(world, indexes, navigator, ground, regions, updates, life, seed);
        for (int count = 0; count < Math.Max(people, Travellers); count++)
        {
            Vector3 at = count < Travellers ? new(4 + (count * 3), 0, 4 + (count * 3)) : Somewhere(layout, count % RegionCount);
            scene._people.Add(world.Create(new NewEntity { Body = new(0.4f, 1.8f), Place = new(at) }));
        }
        world.Land();
        for (int count = 0; count < Travellers; count++)
        {
            regions.AddSource(scene._people[count]);
        }
        scene.UpdateRegions();
        return scene;
    }

    public void Dispose()
    {
        _regions.Dispose();
        _indexes.Dispose();
    }

    public void Replenish()
    {
        World.Land();
        World.Events.Deliver();
        UpdateRegions();
        GiveOrders();
    }

    /// <summary>Lets the regions wake and put to sleep whom they will, and loads and lets go of ground as they want it, as a host does
    /// between steps.</summary>
    public void UpdateRegions()
    {
        Updates.Run(_regions);
        _regions.FillWantedRegions(_wanted);
        foreach (string region in _wanted)
        {
            if (!_navigator.Pieces.Contains(region))
            {
                Bring(region);
            }
        }
        while (_regions.TryLetGo(static _ => false, out string gone))
        {
            LetGo(gone);
        }
    }

    /// <summary>Now and then gives everybody awake a new walk, and has one who travels hurt somebody.</summary>
    public void GiveOrders()
    {
        _turn++;
        if (_turn % ActionEverySteps != 0)
        {
            return;
        }
        WorldView view = World.View;
        for (int index = 0; index < _people.Count; index++)
        {
            EntityId who = _people[index];
            if (!World.Exists(who) || view.IsAway(who))
            {
                continue;
            }
            Vector3 to = index < Travellers
                ? new(1 + ((float)_random.NextDouble() * ((RegionCount * Width) - 2)), 0, 1 + ((float)_random.NextDouble() * (Depth - 2)))
                : Somewhere(_random, (int)(view.GetPlace(who).Position.X / Width));
            World.Attach(who, new Walk(new NavigationPlace(to), speed: index < Travellers ? 4 : 2) { AllowsPartialPath = true });
        }
        EntityId hurt = _people[Travellers + _random.Next(_people.Count - Travellers)];
        if (World.Exists(hurt) && !view.IsAway(hurt))
        {
            World.Request(_life.Harm, new Harm(hurt, 1) { Source = _people[_random.Next(Travellers)] });
        }
    }

    // Apart, since a closure is made where its variables begin, also in a step that has no use for it.
    private void Bring(string region)
    {
        World.ChangeGround(() => _navigator.Add(_ground[region]));
        _regions.MarkLoaded(region);
    }

    private void LetGo(string region) => World.ChangeGround(() => _navigator.Remove(region));

    private static Vector3 Somewhere(Random random, int region)
    {
        int within = Math.Clamp(region, 0, RegionCount - 1);
        return new((within * Width) + 1 + ((float)random.NextDouble() * (Width - 2)), 0, 1 + ((float)random.NextDouble() * (Depth - 2)));
    }
}
