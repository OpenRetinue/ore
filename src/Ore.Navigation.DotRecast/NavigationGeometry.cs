// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation.DotRecast;

/// <summary>The solid ground of a level, from which a navigation mesh is built.</summary>
public sealed record NavigationGeometry
{
    /// <summary>In metres.</summary>
    public required IReadOnlyList<Vector3> Vertices { get; init; }

    /// <summary>Three indices of vertices for each triangle, counter-clockwise when seen from above.</summary>
    public required IReadOnlyList<int> Triangles { get; init; }

    /// <summary>
    /// The layers of each triangle, one bit for each. Nobody walks on a triangle without any, but it is in the way.
    /// </summary>
    public required IReadOnlyList<uint> TriangleLayers { get; init; }

    /// <summary>
    /// The terrain of each triangle, such as a swamp or a road, or null for plain ground. Empty if all of the ground is plain. Where two triangles lie on each other
    /// at nearly the same height, the one with a terrain counts, and of two terrains the later name in ordinal order.
    /// </summary>
    public IReadOnlyList<string?> TriangleTerrains { get; init; } = [];

    /// <summary>Objects that may close the ground later, by the key for <see cref="INavigator.SetClosed"/>.</summary>
    public IReadOnlyDictionary<ulong, NavigationObstacle> PreparedObstacles { get; init; } =
        new Dictionary<ulong, NavigationObstacle>();

    /// <summary>Ground that is there only at times, by the key for <see cref="INavigator.SetClosed"/>, which no prepared obstacle has. The build adds it to the
    /// triangles, so these leave it out.</summary>
    /// <remarks>Of stops that take turns at one place, such as a floor that is whole and then broken, each leaves the ground open that is also that of another one that is
    /// there. If their floors are more than <see cref="NavigationMeshSettings.MaxClimb"/> and less than about <see cref="NavigationMeshSettings.AgentHeight"/> apart in height, the
    /// lower one never has ground. They belong to one region and have the same layers, since a place has the ground of only one of them.</remarks>
    public IReadOnlyDictionary<ulong, NavigationStop> Stops { get; init; } = new Dictionary<ulong, NavigationStop>();

    /// <summary>Which of the prepared obstacles are stops, once these are part of the triangles.</summary>
    internal IReadOnlySet<ulong> StopKeys { get; init; } = new HashSet<ulong>();

    /// <summary>The floors of stops that take turns at one place or reach past their box, by key. Those of all stops until <see cref="TurnFloors.WithTurns"/> has looked.</summary>
    internal IReadOnlyDictionary<ulong, TurnFloor> Turns { get; init; } = new Dictionary<ulong, TurnFloor>();

    internal NavigationGeometry WithStopsBuiltIn(NavigationMeshSettings settings)
    {
        if (Stops.Count == 0)
        {
            return this;
        }
        List<Vector3> vertices = [.. Vertices];
        List<int> triangles = [.. Triangles];
        List<uint> layers = [.. TriangleLayers];
        List<string?> terrains = [.. TriangleTerrains.Count == 0 ? Enumerable.Repeat<string?>(null, layers.Count) : TriangleTerrains];
        Dictionary<ulong, NavigationObstacle> obstacles = new(PreparedObstacles);
        Dictionary<ulong, TurnFloor> floors = [];
        foreach ((ulong key, NavigationStop stop) in Stops.OrderBy(static stop => stop.Key))
        {
            StopGround.ThrowIfInvalid(stop);
            if (stop.GivesWayToFloor && StopOnFloor.IsOnFloor(stop, this, settings))
            {
                continue;
            }
            StopGround.Add(stop, settings.MaxClimb, vertices, triangles);
            floors.Add(key, new([.. Enumerable.Range(layers.Count, (triangles.Count / 3) - layers.Count)], []));
            terrains.AddRange(Enumerable.Repeat(stop.Terrain, (triangles.Count / 3) - layers.Count));
            layers.AddRange(Enumerable.Repeat(stop.Layers, (triangles.Count / 3) - layers.Count));
            if (!obstacles.TryAdd(key, StopGround.ObstacleOf(stop)))
            {
                throw new ArgumentException($"The stop '{stop.Name}' has the key {key} of a prepared obstacle.");
            }
        }
        return new()
        {
            Vertices = vertices,
            Triangles = triangles,
            TriangleLayers = layers,
            TriangleTerrains = terrains.TrueForAll(static terrain => terrain is null) ? [] : terrains,
            PreparedObstacles = obstacles,
            StopKeys = new HashSet<ulong>(floors.Keys),
            Turns = floors,
        };
    }

    internal string? TerrainOf(int triangle) => TriangleTerrains.Count == 0 ? null : TriangleTerrains[triangle];
}
