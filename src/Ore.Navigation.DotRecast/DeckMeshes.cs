// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;

namespace Ore.Navigation.DotRecast;

/// <summary>The ground of the decks of a mesh, each in the frame of its <see cref="NavigationStop"/>. Decks of the same shape have it together, such as that of a platform at each of its stops.</summary>
internal sealed class DeckMeshes
{
    public static readonly DeckMeshes None = new([], []);

    private readonly Dictionary<ulong, NavigationMesh> _shapes;
    private readonly Dictionary<ulong, DeckGround> _stops;

    private DeckMeshes(Dictionary<ulong, NavigationMesh> shapes, Dictionary<ulong, DeckGround> stops) => (_shapes, _stops) = (shapes, stops);

    /// <summary>Builds the ground of all stops that can be a deck. One on which nobody can stand has none.</summary>
    public static DeckMeshes Build(IReadOnlyDictionary<ulong, NavigationStop> stops, NavigationMeshSettings settings, CancellationToken cancellationToken)
    {
        Dictionary<ulong, NavigationMesh> shapes = [];
        Dictionary<ulong, DeckGround> found = [];
        HashSet<ulong> withoutGround = [];
        foreach ((ulong key, NavigationStop stop) in stops.Where(static stop => stop.Value.HasRim).OrderBy(static stop => stop.Key))
        {
            ulong shape = ShapeOf(stop);
            if (!shapes.ContainsKey(shape) && !withoutGround.Contains(shape))
            {
                var mesh = NavigationMesh.BuildDeck(
                    new()
                    {
                        Vertices = stop.Vertices,
                        Triangles = stop.Triangles,
                        TriangleLayers = [.. Enumerable.Repeat(stop.Layers, stop.Triangles.Count / 3)],
                        PreparedObstacles = Enumerable.Range(0, stop.PreparedObstacles.Count).ToDictionary(static index => (ulong)index, index => stop.PreparedObstacles[index]),
                    },
                    settings,
                    cancellationToken);
                if (Array.TrueForAll(mesh.Tiles, static tile => tile is null))
                {
                    withoutGround.Add(shape);
                }
                else
                {
                    shapes.Add(shape, mesh);
                }
            }
            if (shapes.ContainsKey(shape))
            {
                found.Add(key, new(shape, stop.Position, stop.YawRadians));
            }
        }
        return new(shapes, found);
    }

    public bool TryFind(ulong stop, out DeckGround deck) => _stops.TryGetValue(stop, out deck);

    public NavigationMesh? GetMesh(ulong shape) => _shapes.GetValueOrDefault(shape);

    public void MakeReady()
    {
        foreach (NavigationMesh mesh in _shapes.Values)
        {
            mesh.MakeReady();
        }
    }

    public void Save(BinaryWriter writer)
    {
        writer.Write(_shapes.Count);
        foreach ((ulong shape, NavigationMesh mesh) in _shapes.OrderBy(static one => one.Key))
        {
            writer.Write(shape);
            mesh.WriteGround(writer);
        }
        KeyValuePair<ulong, DeckGround>[] stops = [.. _stops.OrderBy(static stop => stop.Key)];
        writer.WriteArray([.. stops.Select(static stop => stop.Key)]);
        writer.WriteArray([.. stops.Select(static stop => stop.Value)]);
    }

    /// <exception cref="InvalidDataException">A stop has a deck that does not exist.</exception>
    public static DeckMeshes Load(BinaryReader reader, NavigationMeshSettings settings)
    {
        Dictionary<ulong, NavigationMesh> shapes = [];
        for (int left = reader.ReadInt32(); left > 0; left--)
        {
            shapes[reader.ReadUInt64()] = NavigationMesh.ReadDeck(reader, settings);
        }
        ulong[] keys = reader.ReadArray<ulong>();
        DeckGround[] stops = reader.ReadArray<DeckGround>();
        return keys.Length == stops.Length && Array.TrueForAll(stops, stop => shapes.ContainsKey(stop.Shape))
            ? new(shapes, keys.Zip(stops).ToDictionary(static pair => pair.First, static pair => pair.Second))
            : throw new InvalidDataException("The navigation mesh is damaged: a stop has a deck that does not exist.");
    }

    // FNV-1a over all that the ground follows from.
    private static ulong ShapeOf(NavigationStop stop)
    {
        ulong hash = 14695981039346656037;
        Add(MemoryMarshal.AsBytes<Vector3>(stop.Vertices.ToArray()));
        Add(MemoryMarshal.AsBytes<int>(stop.Triangles.ToArray()));
        Add(BitConverter.GetBytes(stop.Layers));
        Add(MemoryMarshal.AsBytes<NavigationObstacle>(stop.PreparedObstacles.ToArray()));
        return hash;

        void Add(ReadOnlySpan<byte> bytes)
        {
            foreach (byte one in bytes)
            {
                hash = (hash ^ one) * 1099511628211;
            }
        }
    }
}
