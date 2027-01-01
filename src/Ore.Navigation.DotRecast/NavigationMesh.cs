// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;
using DotRecast.Detour;

namespace Ore.Navigation.DotRecast;

/// <summary>
/// The walkable ground of a level, or of one region of a world, for one size of walker. Building it can take seconds, so do it ahead of time or on
/// another thread, and keep it in a file. It never changes, and several navigators may share it.
/// </summary>
/// <remarks>Reading one from a file is safe on any thread. The regions of a world are built together with
/// <see cref="BuildRegions(IReadOnlyDictionary{string, NavigationGeometry}, NavigationMeshSettings, CancellationToken)"/>, so that their ground joins, and a navigator adds and removes them while playing.</remarks>
public sealed class NavigationMesh
{
    private const int LevelVersion = 19;
    private const int RegionsVersion = 20;

    private readonly bool[]? _owned;
    private readonly GroundRegions? _regions;
    private readonly HashSet<string> _apart;

    // What Detour needs for each slot, made ahead. It writes into it while the tile is placed, so each is given away once.
    private readonly DtMeshData?[] _ready;

    private NavigationMesh(
        string region,
        NavigationGeometry geometry,
        NavigationMeshSettings settings,
        GroundRegions? regions,
        TileBuilder builder,
        MeshTile?[] tiles,
        bool[]? owned,
        IEnumerable<string> apart)
    {
        Region = region;
        Geometry = geometry;
        Settings = settings;
        _regions = regions;
        Builder = builder;
        Tiles = tiles;
        _owned = owned;
        _apart = [.. apart];
        _ready = new DtMeshData?[tiles.Length];
    }

    /// <summary>The settings that the ground was built with.</summary>
    public NavigationMeshSettings Settings { get; }

    /// <summary>The region whose ground this is, or the empty text for a whole level.</summary>
    public string Region { get; }

    /// <summary>The names of the terrains on its walkable ground, such as to compare them with those of the content when the meshes of a world are built.</summary>
    public IReadOnlyCollection<string> Terrains => [.. Builder.Kinds.Select(static kind => kind.Terrain).OfType<string>().Distinct(StringComparer.Ordinal)];

    /// <summary>The tiles in which other regions have ground too, such as where a border does not follow the grid of the tiles or where one lies above another. Such a
    /// tile is there while one of its regions is, and the ground of the others in it is closed. Each region keeps it, so many of them cost memory.</summary>
    public IReadOnlyList<SharedTile> SharedTiles =>
        [.. Enumerable.Range(0, Builder.TileCount).Where(tile => Owns(tile) && Builder.IsShared(tile))
            .Select(tile => new SharedTile(Builder.CellOf(tile).X, Builder.CellOf(tile).Z, [.. Builder.RegionsIn(tile)]))];

    /// <summary>The names of the stops that join no other ground when they are open although they should, right after the build. A mesh from a file has none.</summary>
    public IReadOnlyList<string> UnjoinedStops { get; private set; } = [];

    private static ReadOnlySpan<byte> FileMark => "ORE navigation mesh"u8;

    /// <summary>What the tiles are built from: for a region its own geometry and that of its neighbours near its border.</summary>
    internal NavigationGeometry Geometry { get; }

    internal TileBuilder Builder { get; }

    /// <summary>The decks of its own stops, and not those of its neighbours.</summary>
    internal DeckMeshes Decks { get; private set; } = DeckMeshes.None;

    /// <summary>For each slot of the builder its tile, if there is ground in it.</summary>
    internal MeshTile?[] Tiles { get; }

    internal bool HasGround(int tile) => Tiles[tile] is not null || (Builder.TilesWithVersions.Count > 0 && Builder.SlotsOf(tile).Any(slot => Tiles[slot] is not null));

    /// <summary>Whether a region is never there together with this one.</summary>
    internal bool IsApartFrom(string region) => _apart.Contains(region);

    /// <summary>The regions that have a prepared obstacle, or none for that of a level.</summary>
    internal IEnumerable<string> RegionsOfPrepared(ulong key) => _regions?.OfPrepared[key].Select(region => _regions.Names[region]) ?? [];

    /// <summary>Whether a tile of the builder is ground of this mesh, and not of a neighbour.</summary>
    internal bool Owns(int tile) => _owned?[tile] ?? true;

    /// <summary>Makes ahead what a navigator needs to take up this ground, which is about half of the time that <see cref="DotRecastNavigator.Add"/> takes. Any thread may
    /// do it, also while other ground is in use, so a game does it on the worker that loads a region. It counts for the next time that the ground is added, and a
    /// further call only makes what has been used.</summary>
    public void MakeReady()
    {
        for (int slot = 0; slot < Tiles.Length; slot++)
        {
            if (Tiles[slot] is { } content && Volatile.Read(ref _ready[slot]) is null)
            {
                Volatile.Write(ref _ready[slot], content.ToMeshData(Settings));
            }
        }
        Decks.MakeReady();
    }

    /// <summary>Reads the shape of the ground, without that of other regions in a tile that they share. Nothing of a game in play counts: it is there as if every door were open and
    /// every platform stood at all of its stops. It ends about the radius of a walker before a wall. Any thread may call it, also while the ground is in use.</summary>
    public GroundSurface GetSurface()
    {
        List<Vector3> vertices = [];
        List<int> triangles = [], borders = [];
        for (int tile = 0; tile < Builder.TileCount; tile++)
        {
            if (Owns(tile) && Tiles[Builder.FindSlot(tile, region => region == Region)] is { } content)
            {
                content.AddSurface(Settings, kind => Builder.RegionOf(Builder.Kinds[kind]) is not { } region || region == Region, vertices, triangles, borders);
            }
        }
        return new([.. vertices], [.. triangles], [.. borders]);
    }

    /// <summary>What Detour needs for a tile without boxes, or null if there is no ground in it.</summary>
    internal DtMeshData? TakeData(int slot) => Interlocked.Exchange(ref _ready[slot], null) ?? Tiles[slot]?.ToMeshData(Settings);

    /// <exception cref="ArgumentException">The geometry is empty or does not fit together, or a setting is not
    /// possible.</exception>
    public static NavigationMesh Build(
        NavigationGeometry geometry, NavigationMeshSettings settings, CancellationToken cancellationToken = default)
    {
        ThrowIfInvalid(geometry);
        settings.ThrowIfInvalid();
        IReadOnlyDictionary<ulong, NavigationStop> stops = geometry.Stops;
        geometry = TurnFloors.WithTurns(geometry.WithStopsBuiltIn(settings), settings);
        NavigationMesh mesh = BuildLevel(geometry, settings, new(geometry, settings), cancellationToken);
        mesh.UnjoinedStops = StopGround.FindUnjoined([mesh], stops);
        mesh.Decks = DeckMeshes.Build(stops, settings, cancellationToken);
        return mesh;
    }

    /// <summary>Builds the ground of a deck, of which also a small piece counts.</summary>
    internal static NavigationMesh BuildDeck(NavigationGeometry geometry, NavigationMeshSettings settings, CancellationToken cancellationToken) =>
        BuildLevel(geometry, settings, new(geometry, settings, keepsSmallGround: true), cancellationToken);

    private static NavigationMesh BuildLevel(NavigationGeometry geometry, NavigationMeshSettings settings, TileBuilder builder, CancellationToken cancellationToken)
    {
        var tiles = new MeshTile?[builder.Columns * builder.Rows];
        for (int i = 0; i < tiles.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            tiles[i] = builder.Build(i, []);
        }
        return new("", geometry, settings, regions: null, builder, tiles, owned: null, apart: []);
    }

    /// <summary>
    /// Builds the ground of all regions of a world in one go, so that it joins at their borders. The tiles lie on one grid from the origin,
    /// and a region has the tiles in which its own triangles lie. One with triangles of several belongs to each of them, see <see cref="SharedTiles"/>.
    /// </summary>
    /// <param name="regions">The geometry of each region by its id, all in the frame of the world.</param>
    /// <param name="settings">How the ground is built.</param>
    /// <param name="cancellationToken">Stops the build, which then throws an <see cref="OperationCanceledException"/>.</param>
    /// <exception cref="ArgumentException">A geometry is empty or does not fit together, a setting is not possible, or two regions
    /// give the same key to different obstacles.</exception>
    public static IReadOnlyList<NavigationMesh> BuildRegions(
        IReadOnlyDictionary<string, NavigationGeometry> regions, NavigationMeshSettings settings, CancellationToken cancellationToken = default) =>
        BuildRegions(regions, settings, [], cancellationToken);

    /// <summary>
    /// Builds the ground of all regions of a world in one go, of which some lie over each other and are never there at once. Each of them has its ground as if the other did not
    /// exist, and a navigator refuses to add one while the other is there. A tile near both is built for each of them, and that of a third region changes with the one that is there.
    /// </summary>
    /// <param name="regions">The geometry of each region by its id, all in the frame of the world.</param>
    /// <param name="settings">How the ground is built.</param>
    /// <param name="apart">Each two regions that are never there at once. A pair with a region that has no geometry here does not count.</param>
    /// <param name="cancellationToken">Stops the build, which then throws an <see cref="OperationCanceledException"/>.</param>
    /// <exception cref="ArgumentException">As without the pairs, or a region is apart from itself.</exception>
    public static IReadOnlyList<NavigationMesh> BuildRegions(
        IReadOnlyDictionary<string, NavigationGeometry> regions, NavigationMeshSettings settings, IEnumerable<(string One, string Other)> apart,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(apart);
        settings.ThrowIfInvalid();
        if (regions.Count == 0 || regions.Keys.Any(string.IsNullOrEmpty))
        {
            throw new ArgumentException("A world needs regions, each with an id.", nameof(regions));
        }
        string[] ids = [.. regions.Keys.Order(StringComparer.Ordinal)];
        foreach (string id in ids)
        {
            ThrowIfInvalid(regions[id]);
        }
        (int One, int Other)[] pairs = [.. apart.Select(pair => (One: Array.IndexOf(ids, pair.One), Other: Array.IndexOf(ids, pair.Other))).Where(static pair => pair.One >= 0 && pair.Other >= 0)];
        if (Array.FindIndex(pairs, static pair => pair.One == pair.Other) is >= 0 and int self)
        {
            throw new ArgumentException($"The region '{ids[pairs[self].One]}' is apart from itself.", nameof(apart));
        }
        (NavigationGeometry all, GroundRegions named) = Merge(ids, ids.ToDictionary(id => id, id => regions[id].WithStopsBuiltIn(settings)), pairs);
        all = TurnFloors.WithTurns(all, settings, named);
        Vector3 low = all.Vertices.Aggregate(Vector3.Min);
        Vector3 high = all.Vertices.Aggregate(Vector3.Max);
        TileGrid grid = new(new Vector3(0, low.Y, 0), high.Y);
        // Nothing is built from it, so that it needs no versions.
        TileBuilder whole = new(all, settings, grid, named with { Apart = [] });

        List<NavigationMesh> meshes = [];
        for (int region = 0; region < ids.Length; region++)
        {
            int[] owned = [.. Enumerable.Range(0, whole.Columns * whole.Rows).Where(tile => whole.RegionsIn(tile).Contains(ids[region]))];
            meshes.Add(BuildRegion(region, whole, all, named, owned, settings, grid, cancellationToken));
        }
        foreach (NavigationMesh mesh in meshes)
        {
            // With those near its border, on whose ground a stop can lie too.
            GroundRegions near = mesh._regions!;
            mesh.UnjoinedStops = [.. near.FindSetsTogether([.. Enumerable.Range(0, near.Names.Length)])
                .Select(set => StopGround.FindUnjoined(meshes.Where(other => set.Any(region => near.Names[region] == other.Region)), regions[mesh.Region].Stops))
                .Aggregate(static (one, other) => [.. one.Intersect(other)])];
            mesh.Decks = DeckMeshes.Build(regions[mesh.Region].Stops, settings, cancellationToken);
        }
        return meshes;
    }

    private static (NavigationGeometry All, GroundRegions Named) Merge(
        string[] ids, IReadOnlyDictionary<string, NavigationGeometry> regions, (int One, int Other)[] apart)
    {
        List<Vector3> vertices = [];
        List<int> triangles = [];
        List<uint> layers = [];
        List<string?> terrains = [];
        bool hasTerrain = regions.Values.Any(static geometry => geometry.TriangleTerrains.Count > 0);
        List<int> regionOf = [];
        Dictionary<ulong, NavigationObstacle> obstacles = [];
        Dictionary<ulong, int[]> regionsOfObstacles = [];
        HashSet<ulong> stops = [];
        Dictionary<ulong, TurnFloor> floors = [];
        for (int region = 0; region < ids.Length; region++)
        {
            NavigationGeometry geometry = regions[ids[region]];
            int first = vertices.Count;
            int firstTriangle = layers.Count;
            foreach ((ulong key, TurnFloor floor) in geometry.Turns)
            {
                floors[key] = floor with { Triangles = [.. floors.GetValueOrDefault(key)?.Triangles ?? [], .. floor.Triangles.Select(triangle => triangle + firstTriangle)] };
            }
            vertices.AddRange(geometry.Vertices);
            triangles.AddRange(geometry.Triangles.Select(corner => corner + first));
            layers.AddRange(geometry.TriangleLayers);
            if (hasTerrain)
            {
                terrains.AddRange(Enumerable.Range(0, geometry.TriangleLayers.Count).Select(geometry.TerrainOf));
            }
            regionOf.AddRange(Enumerable.Repeat(region, geometry.TriangleLayers.Count));
            foreach ((ulong key, NavigationObstacle obstacle) in geometry.PreparedObstacles)
            {
                if (obstacles.TryGetValue(key, out NavigationObstacle other) && other != obstacle)
                {
                    throw new ArgumentException($"Two regions give the key {key} to different obstacles.", nameof(regions));
                }
                obstacles[key] = obstacle;
                regionsOfObstacles[key] = [.. regionsOfObstacles.GetValueOrDefault(key, []), region];
            }
            stops.UnionWith(geometry.StopKeys);
        }
        NavigationGeometry all = new()
        {
            Vertices = vertices,
            Triangles = triangles,
            TriangleLayers = layers,
            TriangleTerrains = terrains,
            PreparedObstacles = obstacles,
            StopKeys = stops,
            Turns = floors,
        };
        return (all, new(ids, [.. regionOf], regionsOfObstacles, apart));
    }

    private static NavigationMesh BuildRegion(
        int region, TileBuilder whole, NavigationGeometry all, GroundRegions regions, int[] owned, NavigationMeshSettings settings, TileGrid grid,
        CancellationToken cancellationToken)
    {
        int[] used = [.. owned.SelectMany(whole.TrianglesOf).Distinct().Where(triangle => !regions.AreApart(region, regions.OfTriangles[triangle])).Order()];
        Dictionary<int, int> vertexOf = [];
        List<Vector3> vertices = [];
        List<int> triangles = [];
        foreach (int triangle in used)
        {
            for (int corner = 0; corner < 3; corner++)
            {
                int vertex = all.Triangles[(triangle * 3) + corner];
                if (!vertexOf.TryGetValue(vertex, out int index))
                {
                    vertexOf.Add(vertex, index = vertices.Count);
                    vertices.Add(all.Vertices[vertex]);
                }
                triangles.Add(index);
            }
        }
        HashSet<int> ownedTiles = [.. owned];
        Dictionary<int, int> placeOf = used.Index().ToDictionary(static one => one.Item, static one => one.Index);
        // Whose an obstacle is matters only where regions are apart.
        var regionsOfPrepared = all.PreparedObstacles
            .Where(entry => whole.TilesOf(entry.Value).Any(ownedTiles.Contains))
            .Select(entry => (entry.Key, Regions: regions.OfPrepared[entry.Key].Where(other => !regions.AreApart(region, other)).ToArray()))
            .Where(static entry => entry.Regions.Length > 0)
            .ToDictionary(static entry => entry.Key, static entry => entry.Regions);
        NavigationGeometry geometry = new()
        {
            Vertices = vertices,
            Triangles = triangles,
            TriangleLayers = [.. used.Select(triangle => all.TriangleLayers[triangle])],
            TriangleTerrains = all.TriangleTerrains.Count == 0 ? [] : [.. used.Select(all.TerrainOf)],
            PreparedObstacles = regionsOfPrepared.Keys.ToDictionary(static key => key, key => all.PreparedObstacles[key]),
            StopKeys = all.StopKeys,
            Turns = all.Turns.ToDictionary(
                static floor => floor.Key, floor => floor.Value with { Triangles = [.. floor.Value.Triangles.Where(placeOf.ContainsKey).Select(triangle => placeOf[triangle])] }),
        };
        // Only the names that it needs, in the same order.
        int[] named = [.. used.Select(triangle => regions.OfTriangles[triangle]).Concat(regions.Apart.Length == 0 ? [] : regionsOfPrepared.Values.SelectMany(static one => one)).Distinct().Order()];
        GroundRegions own = new(
            [.. named.Select(one => regions.Names[one])],
            [.. used.Select(triangle => Array.IndexOf(named, regions.OfTriangles[triangle]))],
            regions.Apart.Length == 0 ? [] : regionsOfPrepared.ToDictionary(static entry => entry.Key, entry => entry.Value.Select(one => Array.IndexOf(named, one)).ToArray()),
            [.. regions.Apart.Select(pair => (One: Array.IndexOf(named, pair.One), Other: Array.IndexOf(named, pair.Other))).Where(static pair => pair.One >= 0 && pair.Other >= 0)]);
        TileBuilder builder = new(geometry, settings, grid, own);
        HashSet<(int X, int Z)> cells = [.. owned.Select(whole.CellOf)];
        var tiles = new MeshTile?[builder.SlotCount];
        bool[] isOwned = [.. Enumerable.Range(0, builder.TileCount).Select(tile => cells.Contains(builder.CellOf(tile)))];
        for (int slot = 0; slot < tiles.Length; slot++)
        {
            if (isOwned[builder.TileOfSlot(slot)])
            {
                cancellationToken.ThrowIfCancellationRequested();
                tiles[slot] = builder.Build(slot, []);
            }
        }
        return new(regions.Names[region], geometry, settings, own, builder, tiles, isOwned, regions.Names.Where((_, other) => regions.AreApart(region, other)));
    }

    /// <summary>Writes the mesh together with the geometry, which is needed to close ground during play. The ground of a region is written as
    /// a file of regions with this one.</summary>
    public void Save(Stream stream)
    {
        if (Region.Length > 0)
        {
            SaveRegions(stream, [this]);
            return;
        }
        using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(FileMark);
        writer.Write(LevelVersion);
        WriteSettings(writer, Settings);
        WriteGround(writer);
        Decks.Save(writer);
    }

    /// <summary>Writes the ground of a level or a deck, without its settings.</summary>
    internal void WriteGround(BinaryWriter writer)
    {
        WriteGeometry(writer, Geometry);
        WritePrepared(writer);
        WriteTiles(writer);
    }

    /// <summary>Writes the ground of regions of one world into one file, from which <see cref="LoadRegion"/> reads one at a time.</summary>
    /// <exception cref="ArgumentException">A mesh is not of a region, two have the same region, or their settings differ.</exception>
    public static void SaveRegions(Stream stream, IEnumerable<NavigationMesh> meshes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        NavigationMesh[] all = [.. meshes];
        if (all.Length == 0 || all.Any(mesh => mesh.Region.Length == 0 || mesh.Settings != all[0].Settings)
            || all.Select(mesh => mesh.Region).Distinct(StringComparer.Ordinal).Count() != all.Length)
        {
            throw new ArgumentException("A file of regions needs meshes of different regions with the same settings.", nameof(meshes));
        }
        using BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(FileMark);
        writer.Write(RegionsVersion);
        WriteSettings(writer, all[0].Settings);
        byte[][] blocks = [.. all.Select(mesh => mesh.WriteRegion())];
        writer.Write(all.Length);
        long offset = 0;
        for (int i = 0; i < all.Length; i++)
        {
            writer.Write(all[i].Region);
            writer.Write(offset);
            writer.Write(blocks[i].Length);
            offset += blocks[i].Length;
        }
        foreach (byte[] block in blocks)
        {
            writer.Write(block);
        }
    }

    private byte[] WriteRegion()
    {
        using MemoryStream block = new();
        using (BinaryWriter writer = new(block, Encoding.UTF8, leaveOpen: true))
        {
            Vector3 origin = Builder.Grid.Origin;
            writer.Write(origin.X);
            writer.Write(origin.Y);
            writer.Write(origin.Z);
            writer.Write(Builder.Grid.Top);
            WriteGeometry(writer, Geometry);
            writer.Write(_regions!.Names.Length);
            foreach (string name in _regions.Names)
            {
                writer.Write(name);
            }
            writer.WriteArray(_regions.OfTriangles);
            WriteApart(writer);
            WritePrepared(writer);
            writer.WriteArray([.. Enumerable.Range(0, Builder.TileCount).Where(Owns)]);
            WriteTiles(writer);
            Decks.Save(writer);
        }
        return block.ToArray();
    }

    private void WriteApart(BinaryWriter writer)
    {
        writer.Write(_apart.Count);
        foreach (string name in _apart)
        {
            writer.Write(name);
        }
        writer.WriteArray(_regions!.Apart);
        if (_regions.Apart.Length == 0)
        {
            return;
        }
        writer.Write(_regions.OfPrepared.Count);
        foreach ((ulong key, int[] regions) in _regions.OfPrepared)
        {
            writer.Write(key);
            writer.WriteArray(regions);
        }
    }

    private void WritePrepared(BinaryWriter writer)
    {
        writer.Write(Builder.TileCount);
        for (int tile = 0; tile < Builder.TileCount; tile++)
        {
            writer.WriteArray(Builder.PreparedIn(tile));
        }
    }

    private static void WriteSettings(BinaryWriter writer, NavigationMeshSettings settings)
    {
        writer.Write(settings.AgentRadius);
        writer.Write(settings.AgentHeight);
        writer.Write(settings.MaxClimb);
        writer.Write(settings.MaxSlopeRadians);
        writer.Write(settings.CellSize);
        writer.Write(settings.CellHeight);
        writer.Write(settings.TileSize);
    }

    private static void WriteGeometry(BinaryWriter writer, NavigationGeometry geometry)
    {
        writer.WriteArray(geometry.Vertices.ToArray());
        writer.WriteArray(geometry.Triangles.ToArray());
        writer.WriteArray(geometry.TriangleLayers.ToArray());
        string[] terrains = [.. geometry.TriangleTerrains.OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        writer.Write(terrains.Length);
        foreach (string terrain in terrains)
        {
            writer.Write(terrain);
        }
        writer.WriteArray(terrains.Length == 0 ? [] : geometry.TriangleTerrains.Select(terrain => Array.IndexOf(terrains, terrain)).ToArray());
        writer.WriteArray(geometry.PreparedObstacles.Keys.ToArray());
        writer.WriteArray(geometry.PreparedObstacles.Values.ToArray());
        writer.WriteArray(geometry.PreparedObstacles.Keys.Where(geometry.StopKeys.Contains).ToArray());
        writer.Write(geometry.Turns.Count);
        foreach ((ulong key, TurnFloor floor) in geometry.Turns.OrderBy(static floor => floor.Key))
        {
            writer.Write(key);
            writer.WriteArray(floor.Triangles);
            writer.WriteArray(floor.With);
        }
    }

    private void WriteTiles(BinaryWriter writer)
    {
        writer.Write(Tiles.Count(tile => tile is not null));
        for (int i = 0; i < Tiles.Length; i++)
        {
            if (Tiles[i] is { } tile)
            {
                writer.Write(i);
                tile.Save(writer);
            }
        }
    }

    /// <summary>Reads a mesh of a level, or of the one region in a file of regions.</summary>
    /// <exception cref="InvalidDataException">The stream does not hold a navigation mesh of a known version, or holds several regions.</exception>
    /// <exception cref="EndOfStreamException">The stream ends too early.</exception>
    public static NavigationMesh Load(Stream stream)
    {
        using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
        (int version, NavigationMeshSettings settings) = ReadHeader(reader);
        if (version == LevelVersion)
        {
            return ReadLevel(reader, settings);
        }
        (string Region, long Offset, int Length)[] index = ReadIndex(reader);
        if (index.Length != 1)
        {
            throw new InvalidDataException($"The file has {index.Length} regions. Read one with {nameof(LoadRegion)}.");
        }
        return ReadRegion(reader, settings, index[0].Region);
    }

    /// <summary>The regions in a file of regions.</summary>
    /// <inheritdoc cref="Load" path="/exception"/>
    public static IReadOnlyList<string> ListRegions(Stream stream)
    {
        using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
        return ReadHeader(reader).Version == LevelVersion ? [""] : [.. ReadIndex(reader).Select(entry => entry.Region)];
    }

    /// <summary>Reads the ground of one region from a file of regions, and nothing of the others. The stream has to be seekable.</summary>
    /// <exception cref="KeyNotFoundException">The file has no such region.</exception>
    /// <inheritdoc cref="Load" path="/exception"/>
    public static NavigationMesh LoadRegion(Stream stream, string region)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
        (int version, NavigationMeshSettings settings) = ReadHeader(reader);
        if (version == LevelVersion)
        {
            throw new KeyNotFoundException("The file holds a level, which has no regions.");
        }
        (string Region, long Offset, int Length)[] index = ReadIndex(reader);
        (string Region, long Offset, int Length) entry = index.FirstOrDefault(one => one.Region == region);
        if (entry.Region is null)
        {
            throw new KeyNotFoundException($"The file has no region '{region}'.");
        }
        stream.Seek(entry.Offset, SeekOrigin.Current);
        return ReadRegion(reader, settings, region);
    }

    private static (int Version, NavigationMeshSettings Settings) ReadHeader(BinaryReader reader)
    {
        if (!reader.ReadBytes(FileMark.Length).AsSpan().SequenceEqual(FileMark))
        {
            throw new InvalidDataException("This is not a navigation mesh.");
        }
        int version = reader.ReadInt32();
        if (version is not (LevelVersion or RegionsVersion))
        {
            throw new InvalidDataException(
                $"The navigation mesh has version {version}, and {LevelVersion} or {RegionsVersion} is needed. Build it again.");
        }
        NavigationMeshSettings settings = new()
        {
            AgentRadius = reader.ReadSingle(),
            AgentHeight = reader.ReadSingle(),
            MaxClimb = reader.ReadSingle(),
            MaxSlopeRadians = reader.ReadSingle(),
            CellSize = reader.ReadSingle(),
            CellHeight = reader.ReadSingle(),
            TileSize = reader.ReadSingle(),
        };
        try
        {
            settings.ThrowIfInvalid();
        }
        catch (ArgumentException error)
        {
            throw new InvalidDataException("The navigation mesh is damaged.", error);
        }
        return (version, settings);
    }

    private static (string Region, long Offset, int Length)[] ReadIndex(BinaryReader reader)
    {
        int count = reader.ReadInt32();
        if (count < 0)
        {
            throw new InvalidDataException("The navigation mesh is damaged.");
        }
        var index = new (string Region, long Offset, int Length)[count];
        for (int i = 0; i < count; i++)
        {
            index[i] = (reader.ReadString(), reader.ReadInt64(), reader.ReadInt32());
        }
        return index;
    }

    private static NavigationMesh ReadLevel(BinaryReader reader, NavigationMeshSettings settings)
    {
        NavigationMesh mesh = ReadGround(reader, settings);
        mesh.Decks = DeckMeshes.Load(reader, settings);
        return mesh;
    }

    /// <summary>Reads what <see cref="WriteGround"/> has written of a deck.</summary>
    internal static NavigationMesh ReadDeck(BinaryReader reader, NavigationMeshSettings settings) => ReadGround(reader, settings, keepsSmallGround: true);

    private static NavigationMesh ReadGround(BinaryReader reader, NavigationMeshSettings settings, bool keepsSmallGround = false)
    {
        NavigationGeometry geometry = ReadGeometry(reader);
        TileBuilder builder = ReadBuilder(reader, geometry, settings, keepsSmallGround: keepsSmallGround);
        return new("", geometry, settings, regions: null, builder, ReadTiles(reader, builder), owned: null, apart: []);
    }

    private static NavigationMesh ReadRegion(BinaryReader reader, NavigationMeshSettings settings, string region)
    {
        TileGrid grid = new(new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()), reader.ReadSingle());
        NavigationGeometry geometry = ReadGeometry(reader);
        int count = reader.ReadInt32();
        if (count < 1 || count > geometry.TriangleLayers.Count + geometry.PreparedObstacles.Count)
        {
            throw new InvalidDataException("The navigation mesh is damaged: it names no region, or too many.");
        }
        string[] names = [.. Enumerable.Range(0, count).Select(_ => reader.ReadString())];
        int[] ofTriangles = reader.ReadArray<int>();
        List<string> apart = [];
        for (int left = reader.ReadInt32(); left > 0; left--)
        {
            apart.Add(reader.ReadString());
        }
        (int One, int Other)[] pairs = reader.ReadArray<(int One, int Other)>();
        Dictionary<ulong, int[]> ofPrepared = [];
        for (int left = pairs.Length == 0 ? 0 : reader.ReadInt32(); left > 0; left--)
        {
            ofPrepared[reader.ReadUInt64()] = reader.ReadArray<int>();
        }
        GroundRegions regions = new(names, ofTriangles, ofPrepared, pairs);
        if (ofTriangles.Length != geometry.TriangleLayers.Count || (pairs.Length > 0 && !geometry.PreparedObstacles.Keys.All(ofPrepared.ContainsKey))
            || ofTriangles.Concat(ofPrepared.Values.SelectMany(static one => one)).Concat(pairs.SelectMany(static pair => new[] { pair.One, pair.Other }))
                .Any(one => one < 0 || one >= count))
        {
            throw new InvalidDataException("The navigation mesh is damaged: a triangle or an obstacle is of no region.");
        }
        TileBuilder builder = ReadBuilder(reader, geometry, settings, grid, regions);
        bool[] owned = new bool[builder.TileCount];
        foreach (int tile in reader.ReadArray<int>())
        {
            if (tile < 0 || tile >= owned.Length)
            {
                throw new InvalidDataException("The navigation mesh is damaged: a tile lies outside the region.");
            }
            owned[tile] = true;
        }
        NavigationMesh mesh = new(region, geometry, settings, regions, builder, ReadTiles(reader, builder), owned, apart);
        mesh.Decks = DeckMeshes.Load(reader, settings);
        return mesh;
    }

    private static TileBuilder ReadBuilder(
        BinaryReader reader, NavigationGeometry geometry, NavigationMeshSettings settings, TileGrid? grid = null, GroundRegions? regions = null, bool keepsSmallGround = false)
    {
        List<ulong[]> prepared = [];
        for (int left = reader.ReadInt32(); left > 0; left--)
        {
            prepared.Add(reader.ReadArray<ulong>());
        }
        if (prepared.Exists(keys => Array.Exists(keys, key => !geometry.PreparedObstacles.ContainsKey(key))))
        {
            throw new InvalidDataException("The navigation mesh is damaged: a tile has a prepared obstacle that does not exist.");
        }
        TileBuilder builder;
        try
        {
            builder = new(geometry, settings, grid, regions, [.. prepared], keepsSmallGround);
        }
        catch (ArgumentException error)
        {
            throw new InvalidDataException("The navigation mesh is damaged: it does not say for each tile which prepared obstacles are on it.", error);
        }
        return builder;
    }

    private static NavigationGeometry ReadGeometry(BinaryReader reader)
    {
        Vector3[] vertices = reader.ReadArray<Vector3>();
        int[] triangles = reader.ReadArray<int>();
        uint[] triangleLayers = reader.ReadArray<uint>();
        string?[] triangleTerrains = ReadTerrains(reader, triangleLayers.Length);
        ulong[] keys = reader.ReadArray<ulong>();
        NavigationObstacle[] obstacles = reader.ReadArray<NavigationObstacle>();
        NavigationGeometry geometry = new()
        {
            Vertices = vertices,
            Triangles = triangles,
            TriangleLayers = triangleLayers,
            TriangleTerrains = triangleTerrains,
            PreparedObstacles = keys.Zip(obstacles).ToDictionary(pair => pair.First, pair => pair.Second),
            StopKeys = new HashSet<ulong>(reader.ReadArray<ulong>()),
            Turns = ReadTurns(reader, triangleLayers.Length),
        };
        try
        {
            ThrowIfInvalid(geometry);
        }
        catch (ArgumentException error)
        {
            throw new InvalidDataException("The navigation mesh is damaged.", error);
        }
        return geometry;
    }

    private static Dictionary<ulong, TurnFloor> ReadTurns(BinaryReader reader, int triangles)
    {
        Dictionary<ulong, TurnFloor> found = [];
        for (int left = reader.ReadInt32(); left > 0; left--)
        {
            ulong key = reader.ReadUInt64();
            TurnFloor floor = new(reader.ReadArray<int>(), reader.ReadArray<ulong>());
            if (floor.Triangles.Any(triangle => triangle < 0 || triangle >= triangles) || !found.TryAdd(key, floor))
            {
                throw new InvalidDataException("The navigation mesh is damaged: a floor has a triangle that does not exist, or is there twice.");
            }
        }
        return found;
    }

    // Plain ground has the number -1.
    private static string?[] ReadTerrains(BinaryReader reader, int triangles)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > triangles)
        {
            throw new InvalidDataException("The navigation mesh is damaged: it has an impossible number of terrains.");
        }
        string[] terrains = [.. Enumerable.Range(0, count).Select(_ => reader.ReadString())];
        int[] ofTriangles = reader.ReadArray<int>();
        return ofTriangles.All(one => one >= -1 && one < count)
            ? [.. ofTriangles.Select(one => one < 0 ? null : terrains[one])]
            : throw new InvalidDataException("The navigation mesh is damaged: a triangle has a terrain without a name.");
    }

    private static MeshTile?[] ReadTiles(BinaryReader reader, TileBuilder builder)
    {
        var tiles = new MeshTile?[builder.SlotCount];
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            int index = reader.ReadInt32();
            if (index < 0 || index >= tiles.Length)
            {
                throw new InvalidDataException("The navigation mesh is damaged: a tile lies outside the level.");
            }
            tiles[index] = MeshTile.Load(reader, builder.Kinds.Length, builder.PreparedIn(builder.TileOfSlot(index)).Length);
        }
        return tiles;
    }

    private static void ThrowIfInvalid(NavigationGeometry geometry)
    {
        if (geometry.Triangles.Count == 0 || geometry.Triangles.Count != geometry.TriangleLayers.Count * 3)
        {
            throw new ArgumentException(
                "The ground needs triangles, with three corners and one set of layers for each.");
        }
        if ((geometry.TriangleTerrains.Count != 0 && geometry.TriangleTerrains.Count != geometry.TriangleLayers.Count) || geometry.TriangleTerrains.Contains(""))
        {
            throw new ArgumentException("The ground needs a terrain or null for each triangle, or none at all, and a terrain has a name.");
        }
        if (geometry.Triangles.Any(corner => corner < 0 || corner >= geometry.Vertices.Count))
        {
            throw new ArgumentException("A triangle names a vertex that does not exist.");
        }
        if (geometry.Vertices.Any(vertex => !Vector3.AllWhereAllBitsSet(Vector3.IsFinite(vertex))))
        {
            throw new ArgumentException("A vertex is not finite.");
        }
    }
}

/// <summary>A tile of navigation ground in which several regions have ground, see <see cref="NavigationMesh.SharedTiles"/>.</summary>
/// <param name="X">Its place in the grid: it begins at X times <see cref="NavigationMeshSettings.TileSize"/>, in metres.</param>
/// <param name="Z">Its place along the Z axis, in the same way.</param>
/// <param name="Regions">The regions, in ordinal order.</param>
public sealed record SharedTile(int X, int Z, IReadOnlyList<string> Regions);
