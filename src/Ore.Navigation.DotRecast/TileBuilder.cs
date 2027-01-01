// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

// The part of Build from the filters to the detail mesh follows the steps of RcBuilder.Build in DotRecast 2026.3.1, under its
// licence:
//
// Copyright (c) 2009-2010 Mikko Mononen memon@inside.org
// recast4j copyright (c) 2015-2019 Piotr Piastucki piotr@jtilia.org
// DotRecast Copyright (c) 2023-2024 Choi Ikpil ikpil@naver.com
//
// This software is provided 'as-is', without any express or implied
// warranty.  In no event will the authors be held liable for any damages
// arising from the use of this software.
// Permission is granted to anyone to use this software for any purpose,
// including commercial applications, and to alter it and redistribute it
// freely, subject to the following restrictions:
// 1. The origin of this software must not be misrepresented; you must not
//  claim that you wrote the original software. If you use this software
//  in a product, an acknowledgment in the product documentation would be
//  appreciated but is not required.
// 2. Altered source versions must be plainly marked as such, and must not be
//  misrepresented as being the original software.
// 3. This notice may not be removed or altered from any source distribution.

using System.Numerics;
using DotRecast.Core;
using DotRecast.Core.Numerics;
using DotRecast.Recast;
using static Ore.Navigation.DotRecast.RcVectors;

namespace Ore.Navigation.DotRecast;

/// <summary>Builds the tiles of a navigation mesh from the ground of a level.</summary>
internal sealed class TileBuilder
{
    private const float MinRegionSquareMeters = 1;
    private const float MergeRegionSquareMeters = 20;

    // In cells.
    private const float MaxEdgeError = 1.3f;
    private const float DetailSampleDistance = 6;
    private const float DetailMaxError = 1;

    private const float MaxEdgeMeters = 12;

    private const float Rounding = 1e-3f;

    private readonly NavigationMeshSettings _settings;
    private readonly RcConfig _config;
    private readonly float[] _vertices;
    private readonly List<int>[] _triangles;
    private readonly int[] _corners;
    private readonly int[] _areas;
    private readonly int[] _areasInShared;
    private readonly GroundRegions? _regions;
    private readonly int[][] _regionsIn;

    // Of the tiles that have more than one version, the regions in each, and the slot of the second.
    private readonly SortedDictionary<int, (int[][] Regions, int NextSlot)> _versions = [];
    private readonly List<int> _tilesOfNextSlots = [];
    private readonly ulong[][] _prepared;
    private readonly Dictionary<ulong, int[]> _tilesOfPrepared;
    private readonly IReadOnlyDictionary<ulong, TurnFloor> _turns;

    // For each triangle whether it is that of a floor which takes turns.
    private readonly bool[] _isOfTurn;
    private readonly IReadOnlyDictionary<ulong, NavigationObstacle> _obstacles;

    /// <param name="geometry">The ground to build tiles of.</param>
    /// <param name="settings">How the ground is built.</param>
    /// <param name="grid">Where the tiles lie, or null for a grid of its own from the corner of the geometry.</param>
    /// <param name="regions">Whose ground the geometry is, or null for that of a whole level.</param>
    /// <exception cref="ArgumentException">There are prepared obstacles for another number of tiles.</exception>
    /// <param name="prepared">The prepared obstacles on each tile as a file has them, since another machine can work out others, or null to work them out.</param>
    /// <param name="keepsSmallGround">Whether ground of less than a square metre counts too, as on the deck of a small lift. Elsewhere that is the top of a crate.</param>
    public TileBuilder(
        NavigationGeometry geometry, NavigationMeshSettings settings, TileGrid? grid = null, GroundRegions? regions = null, ulong[][]? prepared = null,
        bool keepsSmallGround = false)
    {
        _settings = settings;
        _regions = regions;
        _obstacles = geometry.PreparedObstacles;
        _turns = geometry.Turns;
        _isOfTurn = new bool[_turns.Count == 0 ? 0 : geometry.TriangleLayers.Count];
        foreach (int triangle in _turns.Values.SelectMany(static floor => floor.Triangles))
        {
            _isOfTurn[triangle] = true;
        }
        _vertices = new float[geometry.Vertices.Count * 3];
        Min = new(float.PositiveInfinity);
        Max = new(float.NegativeInfinity);
        for (int i = 0; i < geometry.Vertices.Count; i++)
        {
            Vector3 vertex = geometry.Vertices[i];
            vertex.CopyTo(_vertices, i * 3);
            Min = Vector3.Min(Min, vertex);
            Max = Vector3.Max(Max, vertex);
        }

        int cells = CellsOf(settings);
        TileWidth = WidthOf(settings);
        Grid = grid ?? new TileGrid(Min, Max.Y);
        _config = new(
            useTiles: true,
            cells,
            cells,
            RcConfig.CalcBorder(settings.AgentRadius, settings.CellSize),
            RcPartition.WATERSHED,
            settings.CellSize,
            settings.CellHeight,
            float.RadiansToDegrees(settings.MaxSlopeRadians),
            settings.AgentHeight,
            settings.AgentRadius,
            settings.MaxClimb,
            keepsSmallGround ? 0 : MinRegionSquareMeters,
            MergeRegionSquareMeters,
            MaxEdgeMeters,
            MaxEdgeError,
            vertsPerPoly: 6,
            DetailSampleDistance,
            DetailMaxError,
            filterLowHangingObstacles: true,
            filterLedgeSpans: true,
            filterWalkableLowHeightSpans: true,
            new RcAreaModification(1),
            buildMeshDetail: true);

        FirstColumn = (int)MathF.Floor((Min.X - Grid.Origin.X) / TileWidth);
        FirstRow = (int)MathF.Floor((Min.Z - Grid.Origin.Z) / TileWidth);
        Columns = Math.Max(1, (int)MathF.Ceiling((Max.X - Grid.Origin.X) / TileWidth) - FirstColumn);
        Rows = Math.Max(1, (int)MathF.Ceiling((Max.Z - Grid.Origin.Z) / TileWidth) - FirstRow);
        _corners = [.. geometry.Triangles];
        _triangles = [.. Enumerable.Range(0, Columns * Rows).Select(_ => new List<int>())];
        float border = _config.BorderSize * settings.CellSize;
        for (int i = 0; i < geometry.TriangleLayers.Count; i++)
        {
            Vector3 a = geometry.Vertices[_corners[i * 3]];
            Vector3 b = geometry.Vertices[_corners[(i * 3) + 1]];
            Vector3 c = geometry.Vertices[_corners[(i * 3) + 2]];
            Vector3 margin = new(border);
            foreach (int tile in TilesIn(
                Vector3.Min(a, Vector3.Min(b, c)) - margin, Vector3.Max(a, Vector3.Max(b, c)) + margin))
            {
                _triangles[tile].Add(i);
            }
        }

        _regionsIn = FindRegionsIn(geometry);
        bool[] isWalkable = FindWalkable(geometry);
        Kinds = KindsOf(geometry, isWalkable);
        Layers = [.. Kinds.Select(static kind => kind.Layers)];
        NoLayers = new uint[Kinds.Length];
        _areas = AreasOf(geometry, isWalkable, isShared: false);
        _areasInShared = _regionsIn.Any(static regions => regions.Length > 1) ? AreasOf(geometry, isWalkable, isShared: true) : _areas;

        _prepared = prepared ?? FindPrepared();
        if (_prepared.Length != TileCount)
        {
            throw new ArgumentException($"There are {TileCount} tiles, and prepared obstacles for {_prepared.Length}.", nameof(prepared));
        }
        _tilesOfPrepared = _prepared.Index().SelectMany(static tile => tile.Item.Select(key => (Key: key, Tile: tile.Index)))
            .GroupBy(static one => one.Key, static one => one.Tile).ToDictionary(static tiles => tiles.Key, static tiles => tiles.ToArray());
        FindVersions();
    }

    // Also ground in the margin and an obstacle beside the tile change it.
    private void FindVersions()
    {
        if (_regions is not { Apart.Length: > 0 })
        {
            return;
        }
        for (int tile = 0; tile < TileCount; tile++)
        {
            int[] near = [.. _triangles[tile].Select(triangle => _regions.OfTriangles[triangle])
                .Concat(_prepared[tile].SelectMany(key => _regions.OfPrepared[key])).Distinct().Order()];
            int[][] versions = _regions.FindSetsTogether(near);
            if (versions.Length > 1)
            {
                _versions.Add(tile, (versions, TileCount + _tilesOfNextSlots.Count));
                _tilesOfNextSlots.AddRange(Enumerable.Repeat(tile, versions.Length - 1));
            }
        }
    }

    public int TileCount => Columns * Rows;

    /// <summary>How many tiles there are to build. Where regions that are never there at once have ground near a tile, it has a version for each set of regions that can be. The
    /// slot of the first version is the number of the tile, and the further ones come after all tiles.</summary>
    public int SlotCount => TileCount + _tilesOfNextSlots.Count;

    /// <summary>The tiles that have more than one version.</summary>
    public IReadOnlyCollection<int> TilesWithVersions => _versions.Keys;

    public int TileOfSlot(int slot) => slot < TileCount ? slot : _tilesOfNextSlots[slot - TileCount];

    public IEnumerable<int> SlotsOf(int tile) =>
        _versions.TryGetValue(tile, out (int[][] Regions, int NextSlot) versions) ? Enumerable.Range(versions.NextSlot, versions.Regions.Length - 1).Prepend(tile) : [tile];

    /// <summary>The slot of the first version of a tile that has all of the regions near it that are there.</summary>
    public int FindSlot(int tile, Func<string, bool> isThere)
    {
        if (!_versions.TryGetValue(tile, out (int[][] Regions, int NextSlot) versions))
        {
            return tile;
        }
        int[] there = [.. versions.Regions.SelectMany(static regions => regions).Distinct().Where(region => isThere(_regions!.Names[region]))];
        int version = Array.FindIndex(versions.Regions, regions => there.All(regions.Contains));
        return version <= 0 ? tile : versions.NextSlot + version - 1;
    }

    // Null where the tile has only one version, in which everything is.
    private int[]? RegionsOfSlot(int slot) => !_versions.TryGetValue(TileOfSlot(slot), out (int[][] Regions, int NextSlot) versions) ? null
        : slot < TileCount ? versions.Regions[0] : versions.Regions[slot - versions.NextSlot + 1];

    /// <summary>The regions with ground in the version of a tile, and not only in its margin, in order.</summary>
    public IEnumerable<string> RegionsInSlot(int slot) =>
        RegionsOfSlot(slot) is { } regions ? _regionsIn[TileOfSlot(slot)].Intersect(regions).Select(region => _regions!.Names[region]) : RegionsIn(slot);

    /// <summary>The prepared obstacles on the version of a tile, by key.</summary>
    public IEnumerable<ulong> PreparedInSlot(int slot) =>
        _prepared[TileOfSlot(slot)].Where(key => IsPreparedIn(key, RegionsOfSlot(slot)));

    private bool IsPreparedIn(ulong key, int[]? regions) => regions is null || _regions!.OfPrepared[key].Any(regions.Contains);

    private ulong[][] FindPrepared()
    {
        List<ulong>[] found = [.. _triangles.Select(_ => new List<ulong>())];
        foreach ((ulong key, NavigationObstacle obstacle) in _obstacles.OrderBy(static entry => entry.Key))
        {
            foreach (int tile in TilesOf(obstacle))
            {
                found[tile].Add(key);
            }
        }
        return [.. found.Select(static keys => keys.ToArray())];
    }

    /// <summary>The kinds of the ground, which the areas of a tile name by their places here, sorted so that two meshes of a world have the same order.</summary>
    public GroundKind[] Kinds { get; }

    /// <summary>The layers of each kind.</summary>
    public uint[] Layers { get; }

    /// <summary>In place of <see cref="Layers"/> while the ground is not there.</summary>
    public uint[] NoLayers { get; }

    /// <summary>The regions with ground in a tile, and not only in its margin, in order.</summary>
    public IEnumerable<string> RegionsIn(int tile) => _regionsIn[tile].Select(region => _regions!.Names[region]);

    public bool IsShared(int tile) => _regionsIn[tile].Length > 1;

    /// <summary>The region of a kind of ground, or null for ground in tiles that are not shared.</summary>
    public string? RegionOf(GroundKind kind) => kind.Region < 0 ? null : _regions!.Names[kind.Region];

    public Vector3 Min { get; }

    public Vector3 Max { get; }

    public float TileWidth { get; }

    public TileGrid Grid { get; }

    public static float WidthOf(NavigationMeshSettings settings) => CellsOf(settings) * settings.CellSize;

    private static int CellsOf(NavigationMeshSettings settings) => Math.Max(1, (int)MathF.Round(settings.TileSize / settings.CellSize));

    /// <summary>The column of the grid where its tiles begin.</summary>
    public int FirstColumn { get; }

    public int FirstRow { get; }

    public int Columns { get; }

    public int Rows { get; }

    /// <summary>The place of a tile in the grid.</summary>
    public (int X, int Z) CellOf(int tile) => (FirstColumn + (tile % Columns), FirstRow + (tile / Columns));

    /// <summary>The prepared obstacles on a tile, by key. The marks of <see cref="TileAreas"/> name them by their place here.</summary>
    public ReadOnlySpan<ulong> PreparedIn(int tile) => _prepared[tile];

    /// <summary>The tiles that have a prepared obstacle in <see cref="PreparedIn"/>.</summary>
    public IReadOnlyList<int> TilesOfPrepared(ulong key) => _tilesOfPrepared.GetValueOrDefault(key, []);

    /// <summary>Between which heights ground is closed by an obstacle.</summary>
    public (float Lowest, float Highest) HeightsClosedBy(NavigationObstacle obstacle) => HeightsClosedBy(_settings, obstacle);

    public static (float Lowest, float Highest) HeightsClosedBy(NavigationMeshSettings settings, NavigationObstacle obstacle) =>
    (
        obstacle.Center.Y - (obstacle.Size.Y / 2) - settings.AgentHeight + (2 * settings.CellHeight),
        obstacle.Center.Y + (obstacle.Size.Y / 2) - (2 * settings.CellHeight)
    );

    /// <summary>The triangles that the tile is built from, its margin included.</summary>
    public IReadOnlyList<int> TrianglesOf(int tile) => _triangles[tile];

    /// <summary>The tiles that change when an obstacle closes the ground.</summary>
    public IEnumerable<int> TilesOf(NavigationObstacle obstacle)
    {
        Vector3[] footprint = Footprint(obstacle);
        Vector3 margin = new((_config.BorderSize + 1) * _settings.CellSize);
        return TilesIn(
            footprint.Aggregate(Vector3.Min) - margin,
            footprint.Aggregate(Vector3.Max) + margin);
    }

    public MeshTile? Build(int slot, IEnumerable<NavigationObstacle> boxes)
    {
        int tile = TileOfSlot(slot);
        (int x, int z) = CellOf(tile);
        int[]? regions = RegionsOfSlot(slot);
        List<int> triangles = regions is null ? _triangles[tile] : [.. _triangles[tile].Where(triangle => regions.Contains(_regions!.OfTriangles[triangle]))];
        if (triangles.Count == 0)
        {
            return null;
        }
        RcBuilderConfig bounds = new(_config, Of(Grid.Origin), Of(new Vector3(Max.X, Grid.Top, Max.Z)), x, z);
        int[] areas = IsShared(tile) ? _areasInShared : _areas;
        RcContext context = new();
        RcHeightfield ground = new(
            bounds.width, bounds.height, bounds.bmin, bounds.bmax, _config.Cs, _config.Ch, _config.BorderSize);
        foreach (int triangle in triangles)
        {
            RcRasterizations.RasterizeTriangle(
                context,
                _vertices,
                _corners[triangle * 3],
                _corners[(triangle * 3) + 1],
                _corners[(triangle * 3) + 2],
                areas[triangle],
                ground,
                _config.WalkableClimb);
        }

        // From here on the steps of RcBuilder.Build in DotRecast 2026.3.1, which has no place for areas that are numbered while they are marked. Compare them when it is updated.
        RcFilters.FilterLowHangingWalkableObstacles(context, _config.WalkableClimb, ground);
        RcFilters.FilterLedgeSpans(context, _config.WalkableHeight, _config.WalkableClimb, ground);
        RcFilters.FilterWalkableLowHeightSpans(context, _config.WalkableHeight, ground);
        RcCompactHeightfield cells = RcCompacts.BuildCompactHeightfield(context, _config.WalkableHeight, _config.WalkableClimb, ground);
        RcAreas.ErodeWalkableArea(context, _config.WalkableRadius, cells);
        TileAreas grounds = Mark(tile, regions, boxes, triangles, areas, new TileMarking(context, cells));
        RcRegions.BuildDistanceField(context, cells);
        RcRegions.BuildRegions(context, cells, _config.MinRegionArea, _config.MergeRegionArea);
        RcContourSet contours = RcContours.BuildContours(
            context, cells, _config.MaxSimplificationError, _config.MaxEdgeLen, RcBuildContoursFlags.RC_CONTOUR_TESS_WALL_EDGES);
        RcPolyMesh mesh = RcMeshs.BuildPolyMesh(context, contours, _config.MaxVertsPerPoly);
        RcPolyMeshDetail detail = RcMeshDetails.BuildPolyMeshDetail(context, mesh, cells, _config.DetailSampleDist, _config.DetailSampleMaxError);
        return MeshTile.From(x, z, mesh, detail, grounds);
    }

    private TileAreas Mark(int tile, int[]? regions, IEnumerable<NavigationObstacle> boxes, List<int> triangles, int[] areas, TileMarking marking)
    {
        marking.Mark(TileAreas.ClosedByBox, boxes.Select(box => VolumeOf(box)));
        ulong[] prepared = _prepared[tile];
        int[] places = [.. Enumerable.Range(0, prepared.Length).Where(place => IsPreparedIn(prepared[place], regions))];
        int[] turning = [.. places.Where(place => _turns.ContainsKey(prepared[place]))];
        if (turning.Length == 0)
        {
            foreach (int place in places)
            {
                marking.Mark(TileAreas.BoxOf(place), [VolumeOf(_obstacles[prepared[place]])]);
            }
            return marking.Finish();
        }

        Dictionary<int, Vector3[]> floors = turning.ToDictionary(
            static place => place,
            place => _turns[prepared[place]].Triangles.Where(triangle => _triangles[tile].BinarySearch(triangle) >= 0)
                .SelectMany(triangle => new[] { CornerOf(triangle, 0), CornerOf(triangle, 1), CornerOf(triangle, 2) }).ToArray());
        Vector3[] others = FindCornersBeside(floors.Values, triangles, areas);
        bool[] isOther = FindOn(others);
        bool[]? isOtherTouched = null;
        // Cells that a stop keeps open for its partners without a floor of its own there, and those of a floor past its own box, as of a rim. Only on these does it matter whether a floor has other ground below it.
        bool[] isOfFloor = new bool[isOther.Length];
        bool[] isKeptOpen = new bool[isOther.Length];
        Dictionary<int, bool[]> closed = [];
        foreach (int place in places)
        {
            MarkedVolume box = VolumeOf(_obstacles[prepared[place]]);
            if (!floors.TryGetValue(place, out Vector3[]? floor))
            {
                marking.Mark(TileAreas.BoxOf(place), [box]);
                continue;
            }
            closed.Add(place, marking.Find([box]));
            marking.Mark(TileAreas.BoxOf(place), closed[place]);

            bool[] isFloor = FindOn(floor);
            bool hasPartners = _turns[prepared[place]].With.Length > 0;
            for (int cell = 0; cell < isFloor.Length; cell++)
            {
                isOfFloor[cell] |= isFloor[cell];
                isKeptOpen[cell] |= isFloor[cell] ? !closed[place][cell] : hasPartners && closed[place][cell];
            }
            // The floor and the ground beside it have all cells that they touch, also where the middle of one lies in a gap between them.
            if (marking.FindBetween(isFloor, isOther) is { } isGap)
            {
                isOtherTouched ??= FindOn(others, (_settings.CellSize / 2) - Rounding);
                bool[] isTouched = FindOn(floor, (_settings.CellSize / 2) - Rounding);
                for (int cell = 0; cell < isFloor.Length; cell++)
                {
                    isFloor[cell] |= isGap[cell] && (isTouched[cell] || isOtherTouched[cell]);
                }
            }
            marking.Mark(TileAreas.FloorOf(place), isFloor);
        }
        foreach (int place in turning)
        {
            bool[][] partners = [.. turning.Where(other => _turns[prepared[place]].With.Contains(prepared[other])).Select(other => closed[other])];
            bool[] isNear = marking.Find([VolumeOf(_obstacles[prepared[place]], StopGround.GapMeters + _settings.CellSize)]);
            for (int cell = 0; cell < isNear.Length; cell++)
            {
                isNear[cell] = isNear[cell] && !closed[place][cell] && Array.Exists(partners, partner => partner[cell]);
                isKeptOpen[cell] |= isNear[cell];
            }
            if (isNear.Contains(true))
            {
                marking.Mark(TileAreas.NearOf(place), isNear);
            }
        }
        for (int cell = 0; cell < isOther.Length; cell++)
        {
            isOther[cell] &= isOfFloor[cell] && isKeptOpen[cell];
        }
        marking.Mark(TileAreas.OtherGround, isOther);
        return marking.Finish();

        // Of two floors a small step apart, only the ground of the upper one is in the mesh, so it counts for the lower one too.
        bool[] FindOn(Vector3[] corners, float sideMeters = Rounding) =>
            marking.FindOn(corners, sideMeters, -2 * _settings.CellHeight, _settings.MaxClimb + (2 * _settings.CellHeight));
    }

    // The corners of the other ground that lies so close to one of some floors that it matters for the cells on it and beside it. A tile can have many thousand triangles.
    private Vector3[] FindCornersBeside(IEnumerable<Vector3[]> floors, List<int> triangles, int[] areas)
    {
        Vector3 margin = new(2 * _settings.CellSize, _settings.MaxClimb + (4 * _settings.CellHeight), 2 * _settings.CellSize);
        (Vector3 Low, Vector3 High)[] bounds = [.. floors.Where(static corners => corners.Length > 0)
            .Select(corners => (corners.Aggregate(Vector3.Min) - margin, corners.Aggregate(Vector3.Max) + margin))];
        List<Vector3> found = [];
        foreach (int triangle in triangles)
        {
            if (areas[triangle] == 0 || _isOfTurn[triangle])
            {
                continue;
            }
            (Vector3 a, Vector3 b, Vector3 c) = (CornerOf(triangle, 0), CornerOf(triangle, 1), CornerOf(triangle, 2));
            Vector3 low = Vector3.Min(a, Vector3.Min(b, c));
            Vector3 high = Vector3.Max(a, Vector3.Max(b, c));
            foreach ((Vector3 lowest, Vector3 highest) in bounds)
            {
                if (Vector3.LessThanOrEqualAll(low, highest) && Vector3.GreaterThanOrEqualAll(high, lowest))
                {
                    found.AddRange([a, b, c]);
                    break;
                }
            }
        }
        return [.. found];
    }

    private Vector3 CornerOf(int triangle, int corner) => new(_vertices.AsSpan(_corners[(triangle * 3) + corner] * 3, 3));

    // A triangle that ends on a border lies on one side.
    private int[][] FindRegionsIn(NavigationGeometry geometry)
    {
        SortedSet<int>[] found = [.. Enumerable.Range(0, Columns * Rows).Select(static _ => new SortedSet<int>())];
        for (int triangle = 0; triangle < _regions?.OfTriangles.Length; triangle++)
        {
            Vector3 a = geometry.Vertices[_corners[triangle * 3]];
            Vector3 b = geometry.Vertices[_corners[(triangle * 3) + 1]];
            Vector3 c = geometry.Vertices[_corners[(triangle * 3) + 2]];
            foreach (int tile in TilesInside(Vector3.Min(a, Vector3.Min(b, c)), Vector3.Max(a, Vector3.Max(b, c))))
            {
                found[tile].Add(_regions.OfTriangles[triangle]);
            }
        }
        return [.. found.Select(static regions => regions.ToArray())];
    }

    private bool[] FindWalkable(NavigationGeometry geometry)
    {
        float lowestNormal = MathF.Cos(_settings.MaxSlopeRadians);
        bool[] isWalkable = new bool[geometry.TriangleLayers.Count];
        for (int i = 0; i < isWalkable.Length; i++)
        {
            Vector3 a = geometry.Vertices[_corners[i * 3]];
            Vector3 normal = Vector3.Normalize(Vector3.Cross(
                geometry.Vertices[_corners[(i * 3) + 1]] - a, geometry.Vertices[_corners[(i * 3) + 2]] - a));
            isWalkable[i] = geometry.TriangleLayers[i] != 0 && normal.Y >= lowestNormal;
        }
        return isWalkable;
    }

    // By region only where regions share a tile, so that a world of many regions does not have the same kind many times.
    private GroundKind[] KindsOf(NavigationGeometry geometry, bool[] isWalkable)
    {
        IEnumerable<int> walkable = Enumerable.Range(0, isWalkable.Length).Where(triangle => isWalkable[triangle]);
        HashSet<GroundKind> kinds = [.. walkable.Select(triangle => new GroundKind(geometry.TriangleLayers[triangle], -1, geometry.TerrainOf(triangle)))];
        // With the ground in the margin, which can be that of a further region.
        kinds.UnionWith(Enumerable.Range(0, _regionsIn.Length).Where(IsShared).SelectMany(tile => _triangles[tile]).Where(triangle => isWalkable[triangle])
            .Select(triangle => new GroundKind(geometry.TriangleLayers[triangle], _regions!.OfTriangles[triangle], geometry.TerrainOf(triangle))));
        return [.. kinds.OrderBy(static kind => kind.Terrain, StringComparer.Ordinal).ThenBy(static kind => kind.Layers).ThenBy(static kind => kind.Region)];
    }

    // From 1, since zero is Recast's own value for ground that nobody walks on.
    private int[] AreasOf(NavigationGeometry geometry, bool[] isWalkable, bool isShared)
    {
        Dictionary<GroundKind, int> areaOf = Enumerable.Range(0, Kinds.Length).ToDictionary(index => Kinds[index], static index => index + 1);
        return
        [
            .. isWalkable.Select((walkable, triangle) => walkable
                ? areaOf.GetValueOrDefault(new(
                    geometry.TriangleLayers[triangle], isShared ? _regions!.OfTriangles[triangle] : -1, geometry.TerrainOf(triangle)))
                : 0),
        ];
    }

    /// <summary>The tiles that a box lies in, without one that it only touches at its border.</summary>
    public IEnumerable<int> TilesInside(Vector3 low, Vector3 high) => TilesUpTo(
        low,
        (int)MathF.Ceiling((high.X - Grid.Origin.X) / TileWidth) - 1,
        (int)MathF.Ceiling((high.Z - Grid.Origin.Z) / TileWidth) - 1);

    private IEnumerable<int> TilesIn(Vector3 low, Vector3 high) => TilesUpTo(
        low,
        (int)MathF.Floor((high.X - Grid.Origin.X) / TileWidth),
        (int)MathF.Floor((high.Z - Grid.Origin.Z) / TileWidth));

    private IEnumerable<int> TilesUpTo(Vector3 low, int highestX, int highestZ)
    {
        int firstColumn = Math.Max(0, (int)MathF.Floor((low.X - Grid.Origin.X) / TileWidth) - FirstColumn);
        int lastColumn = Math.Min(Columns - 1, highestX - FirstColumn);
        int firstRow = Math.Max(0, (int)MathF.Floor((low.Z - Grid.Origin.Z) / TileWidth) - FirstRow);
        int lastRow = Math.Min(Rows - 1, highestZ - FirstRow);
        for (int row = firstRow; row <= lastRow; row++)
        {
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                yield return (row * Columns) + column;
            }
        }
    }

    // A walker's centre stays a radius away from the box, as from walls.
    private Vector3[] Footprint(NavigationObstacle obstacle, float beyond = 0)
    {
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, obstacle.YawRadians);
        float x = (obstacle.Size.X / 2) + _settings.AgentRadius + beyond;
        float z = (obstacle.Size.Z / 2) + _settings.AgentRadius + beyond;
        return
        [
            obstacle.Center + Vector3.Transform(new(-x, 0, -z), turned),
            obstacle.Center + Vector3.Transform(new(-x, 0, z), turned),
            obstacle.Center + Vector3.Transform(new(x, 0, z), turned),
            obstacle.Center + Vector3.Transform(new(x, 0, -z), turned),
        ];
    }

    // Ground is closed where a walker on it would touch the box, and stays open on top of the box.
    private MarkedVolume VolumeOf(NavigationObstacle obstacle, float beyond = 0)
    {
        (float lowest, float highest) = HeightsClosedBy(obstacle);
        return new([.. Footprint(obstacle, beyond).SelectMany(static corner => new[] { corner.X, corner.Y, corner.Z })], lowest, highest);
    }
}
