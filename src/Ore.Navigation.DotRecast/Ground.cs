// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using DotRecast.Core.Numerics;
using DotRecast.Detour;

namespace Ore.Navigation.DotRecast;

/// <summary>The navigation meshes in play, on one grid of tiles, with what is closed on them.</summary>
internal sealed class Ground
{
    // Detour makes room for all tiles when the mesh is made. Regions come and go while a game plays, so their ground has this much from the start.
    private const int MostTiles = 1 << 14;

    private const float SameMeters = 0.01f;
    private const float SameRadians = 0.001f;

    private readonly NavigationMeshSettings _settings;
    private readonly Vector3 _origin;
    private readonly Dictionary<string, NavigationMesh> _pieces = new(StringComparer.Ordinal);
    private readonly Dictionary<(int X, int Z), Tile> _tiles = [];

    // Those that are placed, by the number that Detour gave them.
    private readonly Tile?[] _placed;

    // The regions of which some tiles may be placed already and whose ground is not there yet, with the index of the next tile to look at.
    private readonly Dictionary<string, (NavigationMesh Piece, int Next)> _coming = new(StringComparer.Ordinal);
    private readonly Dictionary<ulong, NavigationObstacle> _boxes = [];
    private readonly HashSet<ulong> _closed = [];

    // What was opened, also before its ground is there. Stops are closed otherwise.
    private readonly HashSet<ulong> _opened = [];

    // The prepared obstacle that stands for a box, and how many close each, since a box and the game can close the same one.
    private readonly Dictionary<ulong, ulong> _preparedOfBox = [];
    private readonly Dictionary<ulong, int> _closers = [];
    private readonly HashSet<(int X, int Z)> _outdated = [];
    private readonly Dictionary<uint, GroundLabels> _labels = [];
    private Dictionary<ulong, NavigationObstacle> _prepared = [];
    private readonly Dictionary<string, float> _costs = new(StringComparer.Ordinal);
    private GroundFilter? _labelFilter;
    private readonly int _mostTiles;
    private int _placedTiles;

    public Ground(NavigationMeshSettings settings, Vector3 origin, int mostTiles = MostTiles)
    {
        settings.ThrowIfInvalid();
        (_settings, _origin, _mostTiles) = (settings, origin, Math.Max(1, mostTiles));
        float tileWidth = TileBuilder.WidthOf(settings);
        DtNavMeshParams layout = new()
        {
            orig = new(origin.X, origin.Y, origin.Z),
            tileWidth = tileWidth,
            tileHeight = tileWidth,
            maxTiles = _mostTiles,
            maxPolys = 1 << DtDetour.DT_POLY_BITS,
        };
        Mesh.Init(layout, DtDetour.DT_VERTS_PER_POLYGON);
        _placed = new Tile?[Mesh.GetMaxTiles()];
        Query = new HeapQuery(Mesh, this);
    }

    /// <summary>With room for no more tiles than some ground has that nothing else joins.</summary>
    public static Ground ForOnly(params IReadOnlyCollection<NavigationMesh> pieces)
    {
        NavigationMesh first = pieces.First();
        // Also for those without ground, so that no box can ever make one more than there is room for.
        return new(first.Settings, first.Builder.Grid.Origin, Math.Min(MostTiles, pieces.Sum(static piece => CellsOf(piece).Count())));
    }

    public DtNavMesh Mesh { get; } = new();

    public HeapQuery Query { get; }

    /// <summary>Changes when a path may no longer hold.</summary>
    public long Revision { get; private set; }

    /// <summary>Changes when ground was added or opened.</summary>
    public long Additions { get; private set; }

    public IReadOnlyCollection<string> Pieces => _pieces.Keys;

    /// <summary>The corners of the box around all ground in play, if there is any.</summary>
    public Vector3 Min { get; private set; }

    public Vector3 Max { get; private set; }

    public bool IsEmpty => _pieces.Count == 0;

    /// <summary>The terrains of all ground in play.</summary>
    public HashSet<string> Terrains { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether any ground in play costs a path more than its length.</summary>
    public bool HasCosts { get; private set; }

    /// <summary>How often a cost was changed.</summary>
    public long CostChanges { get; private set; }

    public Dictionary<(int X, int Z), Tile>.ValueCollection Tiles => _tiles.Values;

    /// <exception cref="ArgumentException">A piece of this region is there already, or it was built with other settings or on
    /// another grid.</exception>
    /// <exception cref="InvalidOperationException">With it there would be more tiles of ground at once than a navigator holds.</exception>
    public void Add(NavigationMesh piece)
    {
        if (!IsComing(piece))
        {
            Expect(piece);
        }
        _coming.Remove(piece.Region);
        _pieces.Add(piece.Region, piece);
        for (int i = 0; i < piece.Builder.TileCount; i++)
        {
            if (piece.Owns(i))
            {
                _tiles[piece.Builder.CellOf(i)].Open(piece);
            }
        }
        FindOtherVersions();
        UpdatePrepared();
        foreach (ulong key in piece.Geometry.StopKeys)
        {
            if (!_opened.Contains(key) && _closed.Add(key))
            {
                Close(key);
            }
        }
        foreach ((ulong key, NavigationObstacle box) in _boxes)
        {
            if (_preparedOfBox.ContainsKey(key))
            {
                continue;
            }
            if (FindPrepared(box) is { } prepared)
            {
                // The ground that came prepared it, so the box no longer counts on the ground that was there.
                RemoveFromTiles(key, box);
                _preparedOfBox.Add(key, prepared);
                Close(prepared);
            }
            else
            {
                AddBox(piece, key, box);
            }
        }
        foreach ((int X, int Z) cell in CellsOf(piece))
        {
            // One that another region had there already stays as it is, and only opens the ground of this one.
            if (_outdated.Remove(cell) || _tiles[cell].Reference == 0)
            {
                Place(cell);
            }
            else
            {
                // What closes since it was placed ahead has not reached it.
                _tiles[cell].UpdateClosed(_closers);
            }
        }
        UpdateWhatIsThere();
        Version++;
        Additions++;
    }

    private bool IsComing(NavigationMesh piece) => _coming.TryGetValue(piece.Region, out (NavigationMesh Piece, int Next) coming)
        && (coming.Piece == piece ? true : throw new ArgumentException($"Other ground of '{piece.Region}' is on its way already.", nameof(piece)));

    /// <summary>Places some of the tiles of a region whose ground comes with <see cref="Add"/>, and which nobody can walk on until then.</summary>
    /// <returns>Whether all are placed.</returns>
    /// <inheritdoc cref="Add" path="/exception"/>
    public bool AddAhead(NavigationMesh piece, int mostTiles)
    {
        if (!IsComing(piece))
        {
            Expect(piece);
            _coming.Add(piece.Region, (piece, 0));
        }
        int next = _coming[piece.Region].Next;
        for (; next < piece.Builder.TileCount && mostTiles > 0; next++)
        {
            if (piece.Owns(next) && piece.HasGround(next) && piece.Builder.CellOf(next) is var cell && _tiles[cell].Reference == 0)
            {
                Place(cell);
                mostTiles--;
            }
        }
        _coming[piece.Region] = (piece, next);
        return next == piece.Builder.TileCount;
    }

    // Takes the tiles of a region for it, without placing them.
    private void Expect(NavigationMesh piece)
    {
        TileBuilder builder = piece.Builder;
        if (_pieces.ContainsKey(piece.Region))
        {
            throw new ArgumentException($"The ground of '{piece.Region}' is there already.", nameof(piece));
        }
        if (piece.Settings != _settings || builder.Grid.Origin.X != _origin.X || builder.Grid.Origin.Z != _origin.Z)
        {
            throw new ArgumentException("The ground was built with other settings or on another grid, so it does not join.", nameof(piece));
        }
        if (_pieces.Values.Concat(_coming.Values.Select(static coming => coming.Piece)).FirstOrDefault(other => other.IsApartFrom(piece.Region)) is { } apart)
        {
            throw new ArgumentException($"The ground of '{piece.Region}' is never there together with that of '{apart.Region}'. Let that go first.", nameof(piece));
        }
        for (int i = 0; i < builder.TileCount; i++)
        {
            if (piece.Owns(i) && _tiles.TryGetValue(builder.CellOf(i), out Tile? there) && !there.IsSharedWith(piece, i))
            {
                throw new ArgumentException($"The ground of '{piece.Region}' lies in a tile that other ground has.", nameof(piece));
            }
        }
        int tiles = Enumerable.Range(0, builder.TileCount).Count(i => piece.Owns(i) && piece.HasGround(i) && !_tiles.ContainsKey(builder.CellOf(i)));
        if (_placedTiles + tiles > _mostTiles)
        {
            throw new InvalidOperationException(
                $"The ground of '{piece.Region}' has {tiles} tiles that are not there yet, and with the {_placedTiles} there already it would be more than the {_mostTiles} that can be loaded at once. "
                + (_mostTiles < MostTiles ? "A navigator that begins with the ground of a whole level has room for that alone. Begin with the settings instead." : "Let other regions go first."));
        }
        _placedTiles += tiles;
        for (int i = 0; i < builder.TileCount; i++)
        {
            if (piece.Owns(i))
            {
                if (!_tiles.TryGetValue(builder.CellOf(i), out Tile? tile))
                {
                    _tiles.Add(builder.CellOf(i), tile = new Tile());
                }
                tile.Hold(piece, i);
            }
        }
    }

    public bool Remove(string region)
    {
        bool wasThere = _pieces.Remove(region, out NavigationMesh? piece);
        if (!wasThere)
        {
            if (!_coming.Remove(region, out (NavigationMesh Piece, int Next) coming))
            {
                return false;
            }
            piece = coming.Piece;
        }
        bool changes = wasThere;
        foreach ((int X, int Z) cell in CellsOf(piece!))
        {
            Tile tile = _tiles[cell];
            bool hasContent = tile.Piece.HasGround(tile.Local);
            if (!tile.LetGo(piece!, out bool isOutdated))
            {
                if (isOutdated)
                {
                    changes = true;
                    _outdated.Add(cell);
                }
                continue;
            }
            _tiles.Remove(cell);
            _placedTiles -= hasContent ? 1 : 0;
            if (tile.Reference != 0)
            {
                TakeAway(tile);
                ForgetBorders(cell);
            }
            _outdated.Remove(cell);
        }
        changes |= FindOtherVersions();
        if (changes)
        {
            UpdatePrepared();
            UpdateWhatIsThere();
            Version++;
            Revision++;
        }
        return true;
    }

    public DeckGround? FindDeck(ulong stop)
    {
        foreach (NavigationMesh piece in _pieces.Values)
        {
            if (piece.Decks.TryFind(stop, out DeckGround deck))
            {
                return deck;
            }
        }
        return null;
    }

    public NavigationMesh? FindMeshOfDeck(ulong shape)
    {
        foreach (NavigationMesh piece in _pieces.Values)
        {
            if (piece.Decks.GetMesh(shape) is { } mesh)
            {
                return mesh;
            }
        }
        return null;
    }

    private bool IsHere(string region) => _pieces.ContainsKey(region) || _coming.ContainsKey(region);

    // The version of a tile goes by what is there alone, so that the ground does not depend on what was there before.
    private bool FindOtherVersions()
    {
        bool isAny = false;
        foreach (NavigationMesh piece in _pieces.Values)
        {
            foreach (int local in piece.Builder.TilesWithVersions)
            {
                if (piece.Owns(local) && piece.Builder.CellOf(local) is var cell && _tiles[cell] is { Slot: >= 0 } tile && tile.Piece == piece
                    && piece.Builder.FindSlot(local, IsHere) != tile.Slot)
                {
                    isAny |= _outdated.Add(cell);
                }
            }
        }
        if (isAny)
        {
            Version++;
            Revision++;
            Additions++;
        }
        return isAny;
    }

    /// <summary>The layers of a polygon, and none for that of a region that is not there, in a tile that it shares.</summary>
    public uint LayersOf(DtMeshTile tile, DtPoly polygon) => TileOf(tile).LayersOf(polygon.flags);

    /// <summary>The terrain of a polygon, or null for plain ground.</summary>
    public string? TerrainOf(DtMeshTile tile, DtPoly polygon) => TileOf(tile).KindOf(polygon.flags).Terrain;

    /// <summary>What a metre on a polygon costs a path, where 1 is plain ground.</summary>
    public float CostOf(DtMeshTile tile, DtPoly polygon) => HasCosts ? TileOf(tile).CostOf(polygon.flags) : 1;

    public void SetCost(string terrain, float cost)
    {
        if (_costs.GetValueOrDefault(terrain, 1) != cost)
        {
            _costs[terrain] = cost;
            CostChanges++;
            UpdateCosts();
        }
    }

    private void UpdateCosts()
    {
        HasCosts = Terrains.Any(terrain => _costs.GetValueOrDefault(terrain, 1) != 1);
        if (!HasCosts)
        {
            return;
        }
        Dictionary<TileBuilder, float[]> known = [];
        foreach (Tile tile in _tiles.Values)
        {
            TileBuilder builder = tile.Piece.Builder;
            if (!known.TryGetValue(builder, out float[]? costs))
            {
                costs = [.. builder.Kinds.Select(kind => kind.Terrain is { } terrain ? _costs.GetValueOrDefault(terrain, 1) : 1)];
                known.Add(builder, costs);
            }
            tile.Costs = costs;
        }
    }

    public bool IsClosed(DtMeshTile tile, DtPoly polygon) => TileOf(tile).IsClosed(polygon.flags);

    /// <returns>Whether no tile has to be built again for it.</returns>
    public bool SetBox(ulong key, NavigationObstacle box)
    {
        if (_boxes.TryGetValue(key, out NavigationObstacle current))
        {
            if (current == box)
            {
                return _preparedOfBox.ContainsKey(key);
            }
            RemoveBox(key);
        }
        _boxes.Add(key, box);
        if (FindPrepared(box) is { } prepared)
        {
            _preparedOfBox.Add(key, prepared);
            Close(prepared);
            return true;
        }
        foreach (NavigationMesh piece in _pieces.Values)
        {
            AddBox(piece, key, box);
        }
        Version++;
        Revision++;
        return false;
    }

    public bool RemoveBox(ulong key)
    {
        if (!_boxes.Remove(key, out NavigationObstacle box))
        {
            return false;
        }
        if (_preparedOfBox.Remove(key, out ulong prepared))
        {
            Open(prepared);
            return true;
        }
        RemoveFromTiles(key, box);
        Version++;
        Additions++;
        return true;
    }

    // A region that is still coming can have a tile with the box on it, from one that shared the tile and has gone.
    private void RemoveFromTiles(ulong key, in NavigationObstacle box)
    {
        foreach (NavigationMesh piece in _pieces.Values.Concat(_coming.Values.Select(static coming => coming.Piece)))
        {
            foreach ((int X, int Z) cell in OwnedCells(piece, piece.Builder.TilesOf(box)))
            {
                if (_tiles[cell].Boxes.Remove(key))
                {
                    _outdated.Add(cell);
                }
            }
        }
    }

    public void SetClosed(ulong key, bool closed)
    {
        _ = closed ? _opened.Remove(key) : _opened.Add(key);
        if (!(closed ? _closed.Add(key) : _closed.Remove(key)))
        {
            return;
        }
        if (closed)
        {
            Close(key);
        }
        else
        {
            Open(key);
        }
    }

    private void AddBox(NavigationMesh piece, ulong key, in NavigationObstacle box)
    {
        foreach ((int X, int Z) cell in OwnedCells(piece, piece.Builder.TilesOf(box)))
        {
            _tiles[cell].Boxes[key] = box;
            _outdated.Add(cell);
        }
    }

    private void Close(ulong prepared)
    {
        int closers = _closers.GetValueOrDefault(prepared);
        _closers[prepared] = closers + 1;
        if (closers == 0)
        {
            Switch(prepared, closed: true);
        }
    }

    private void Open(ulong prepared)
    {
        if (--_closers[prepared] == 0)
        {
            _closers.Remove(prepared);
            Switch(prepared, closed: false);
        }
    }

    private void Switch(ulong key, bool closed)
    {
        if (!_prepared.ContainsKey(key))
        {
            return;
        }
        foreach (NavigationMesh piece in _pieces.Values)
        {
            foreach ((int X, int Z) cell in OwnedCells(piece, piece.Builder.TilesOfPrepared(key)))
            {
                _tiles[cell].UpdateClosed(_closers);
            }
        }
        Version++;
        if (closed)
        {
            Revision++;
        }
        else
        {
            Additions++;
        }
    }

    private ulong? FindPrepared(in NavigationObstacle box)
    {
        foreach ((ulong key, NavigationObstacle prepared) in _prepared)
        {
            if (IsSame(prepared, box))
            {
                return key;
            }
        }
        return null;
    }

    // The same door, worked out by the game and from its volume. Turned by half a circle, a box is the same.
    private static bool IsSame(in NavigationObstacle one, in NavigationObstacle other) =>
        Vector3.Distance(one.Center, other.Center) <= SameMeters
            && Vector3.Distance(one.Size, other.Size) <= SameMeters
            && Math.Abs(MathF.IEEERemainder(one.YawRadians - other.YawRadians, MathF.PI)) <= SameRadians;

    /// <summary>Builds the tiles again whose boxes changed. Every question does this first.</summary>
    public void Update()
    {
        foreach ((int X, int Z) cell in _outdated)
        {
            Place(cell);
        }
        _outdated.Clear();
    }

    /// <summary>The share of a straight way before it enters an obstacle, measured without the radius of a walker. Those that its start is
    /// in do not count.</summary>
    public float ShareBeforeObstacles(Vector3 from, Vector3 to)
    {
        float share = 1;
        foreach (NavigationObstacle box in _boxes.Values)
        {
            share = Math.Min(share, ShareBefore(box, from, to));
        }
        foreach (ulong key in _closed)
        {
            if (_prepared.TryGetValue(key, out NavigationObstacle obstacle) && !IsAnotherThere(key))
            {
                share = Math.Min(share, ShareBefore(obstacle, from, to));
            }
        }
        return share;
    }

    private bool IsAnotherThere(ulong key)
    {
        foreach (NavigationMesh piece in _pieces.Values)
        {
            if (piece.Geometry.Turns.TryGetValue(key, out TurnFloor? floor) && Array.Exists(floor.With, other => !_closed.Contains(other)))
            {
                return true;
            }
        }
        return false;
    }

    private float ShareBefore(in NavigationObstacle box, Vector3 from, Vector3 to)
    {
        var turnedBack = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -box.YawRadians);
        Vector3 start = Vector3.Transform(from - box.Center, turnedBack);
        Vector3 way = Vector3.Transform(to - from, turnedBack);
        Vector3 half = box.Size / 2;
        float enters = 0;
        float leaves = 1;
        if (!Cut(start.X, way.X, half.X, ref enters, ref leaves) || !Cut(start.Z, way.Z, half.Z, ref enters, ref leaves) || leaves <= 0)
        {
            return 1;
        }
        bool startsInside = Math.Abs(start.X) < half.X && Math.Abs(start.Z) < half.Z;
        float height = from.Y + ((to.Y - from.Y) * enters);
        (float lowest, float highest) = TileBuilder.HeightsClosedBy(_settings, box);
        return startsInside || height < lowest || height > highest ? 1 : enters;
    }

    // Cuts a way down to the part that lies between two parallel sides of a box.
    private static bool Cut(float start, float way, float half, ref float enters, ref float leaves)
    {
        if (way == 0)
        {
            return Math.Abs(start) < half;
        }
        float one = (-half - start) / way;
        float other = (half - start) / way;
        enters = Math.Max(enters, Math.Min(one, other));
        leaves = Math.Min(leaves, Math.Max(one, other));
        return enters <= leaves;
    }

    /// <summary>Goes up with every change of the ground. The tiles of one are placed before the next question is answered.</summary>
    public long Version { get; private set; }

    public GroundLabels LabelsFor(uint layers)
    {
        if (!_labels.TryGetValue(layers, out GroundLabels? labels))
        {
            labels = new();
            _labels.Add(layers, labels);
        }
        if (labels.Version != Version)
        {
            _labelFilter ??= new GroundFilter(this);
            _labelFilter.Layers = layers;
            labels.Update(this, _labelFilter);
            labels.Version = Version;
        }
        return labels;
    }

    /// <summary>
    /// The ground nearest to a point, within a box around it. Ground no farther than the straight reach under or above
    /// the point goes first.
    /// </summary>
    public NearestGround FindNearest(
        RcVec3f point, float reach, float reachUp, GroundFilter filter, float straightReach = 0)
    {
        NearestGround nearest = new(Query, point, straightReach);
        QueryNear(point, reach, reachUp, filter, ref nearest);
        return nearest;
    }

    /// <summary>Finds the sides of the polygons near a point.</summary>
    public void FindLines(Vector3 middle, float radius, GroundFilter filter, List<GroundLine> found)
    {
        GroundLines lines = new(this, middle, radius, found);
        QueryNear(new(middle.X, middle.Y, middle.Z), radius, radius, filter, ref lines);
    }

    /// <summary>Shows a query the polygons within a box around a point.</summary>
    public void QueryNear<TQuery>(RcVec3f point, float reach, float reachUp, GroundFilter filter, ref TQuery query)
        where TQuery : struct, IDtPolyQuery
    {
        const float Margin = 1;
        RcVec3f margin = new(Margin, Margin, Margin);
        RcVec3f box = new(reach, reachUp, reach);
        // Detour goes through every tile that the box would cover, also where there is none.
        RcVec3f low = RcVec3f.Max(point - box, new RcVec3f(Min.X, Min.Y, Min.Z) - margin);
        RcVec3f high = RcVec3f.Min(point + box, new RcVec3f(Max.X, Max.Y, Max.Z) + margin);
        if (!IsEmpty && low.X <= high.X && low.Y <= high.Y && low.Z <= high.Z)
        {
            Query.QueryPolygons((low + high) * 0.5f, (high - low) * 0.5f, filter, ref query);
        }
    }

    private Tile TileOf(DtMeshTile tile) => _placed[tile.index]!;

    private static IEnumerable<(int X, int Z)> CellsOf(NavigationMesh piece) =>
        Enumerable.Range(0, piece.Builder.TileCount).Where(piece.Owns).Select(piece.Builder.CellOf);

    private static IEnumerable<(int X, int Z)> OwnedCells(NavigationMesh piece, IEnumerable<int> locals) =>
        locals.Where(piece.Owns).Select(piece.Builder.CellOf);

    private void UpdatePrepared()
    {
        _prepared = [];
        foreach (NavigationMesh piece in _pieces.Values)
        {
            foreach ((ulong key, NavigationObstacle obstacle) in piece.Geometry.PreparedObstacles)
            {
                if (piece.Builder.TilesWithVersions.Count == 0 || piece.RegionsOfPrepared(key).Any(region => !_pieces.Values.Any(other => other.IsApartFrom(region))))
                {
                    _prepared[key] = obstacle;
                }
            }
        }
    }

    private void UpdateWhatIsThere()
    {
        Min = new(float.PositiveInfinity);
        Max = new(float.NegativeInfinity);
        Terrains.Clear();
        foreach (NavigationMesh piece in _pieces.Values)
        {
            Terrains.UnionWith(piece.Terrains);
            Min = Vector3.Min(Min, piece.Builder.Min);
            Max = Vector3.Max(Max, piece.Builder.Max);
        }
        UpdateCosts();
    }

    /// <summary>Whether a point lies within the tiles of a region that is there, or anywhere for the ground of a whole level. In a tile that regions share, one of
    /// them is enough, also at a point over the ground of another.</summary>
    public bool IsLoaded(Vector3 point)
    {
        if (_pieces.ContainsKey(""))
        {
            return true;
        }
        float width = TileBuilder.WidthOf(_settings);
        int x = (int)MathF.Floor((point.X - _origin.X) / width);
        int z = (int)MathF.Floor((point.Z - _origin.Z) / width);
        return _tiles.TryGetValue((x, z), out Tile? tile) && tile.IsOpen;
    }

    private void Place((int X, int Z) cell)
    {
        Tile tile = _tiles[cell];
        if (tile.Reference != 0)
        {
            TakeAway(tile);
        }
        ForgetBorders(cell);
        tile.Slot = tile.Piece.Builder.FindSlot(tile.Local, IsHere);
        MeshTile? content = tile.Boxes.Count == 0 ? tile.Piece.Tiles[tile.Slot] : tile.Piece.Builder.Build(tile.Slot, tile.Boxes.Values);
        DtMeshData? data = tile.Boxes.Count == 0 ? tile.Piece.TakeData(tile.Slot) : content?.ToMeshData(_settings);
        if (data is not null)
        {
            DtStatus status = Mesh.AddTile(data, 0, 0, out long reference);
            if (status.Failed())
            {
                throw new InvalidOperationException($"The tile {cell.X}, {cell.Z} of the navigation mesh could not be placed.");
            }
            tile.Reference = reference;
            tile.SetGrounds(content!.Grounds, _closers);
            _placed[DtDetour.DecodePolyIdTile(reference)] = tile;
        }
    }

    private void TakeAway(Tile tile)
    {
        _placed[DtDetour.DecodePolyIdTile(tile.Reference)] = null;
        Mesh.RemoveTile(tile.Reference);
        tile.Reference = 0;
    }

    // Detour links a tile with the eight around it, and changes their links too.
    private void ForgetBorders((int X, int Z) cell)
    {
        for (int z = cell.Z - 1; z <= cell.Z + 1; z++)
        {
            for (int x = cell.X - 1; x <= cell.X + 1; x++)
            {
                if (_tiles.TryGetValue((x, z), out Tile? tile))
                {
                    tile.HasBorders = false;
                }
            }
        }
    }

    /// <summary>The links from the polygons of a tile that is placed to those of other tiles.</summary>
    public List<(int Polygon, int OtherTile, int OtherPolygon)> BordersOf(Tile tile)
    {
        if (tile.HasBorders)
        {
            return tile.Borders;
        }
        tile.Borders.Clear();
        DtMeshTile placed = Mesh.GetTileByRef(tile.Reference);
        for (int polygon = 0; polygon < placed.data.header.polyCount; polygon++)
        {
            for (int link = placed.data.polys[polygon].firstLink; link != DtDetour.DT_NULL_LINK; link = placed.links[link].next)
            {
                long next = placed.links[link].refs;
                if (next != 0 && DtDetour.DecodePolyIdTile(next) != placed.index)
                {
                    tile.Borders.Add((polygon, DtDetour.DecodePolyIdTile(next), DtDetour.DecodePolyIdPoly(next)));
                }
            }
        }
        tile.HasBorders = true;
        return tile.Borders;
    }

    public sealed class Tile
    {
        // The regions that are there and have ground in the tile. All have the same tile, and the first is the one that it is placed from.
        private readonly List<(NavigationMesh Piece, int Local, bool IsOpen)> _holders = [];

        // Those of what is placed, and for each whether it is closed.
        private TileAreas _grounds = TileAreas.None;
        private bool[] _isClosed = [];

        // What is placed keeps the numbers of its kinds and of its obstacles until it is placed again, which may be after its piece has gone.
        private NavigationMesh? _placedFrom;
        private int _placedLocal;

        public NavigationMesh Piece => _holders[0].Piece;

        /// <summary>Its index in the builder of its piece.</summary>
        public int Local => _holders[0].Local;

        /// <summary>That of its version which was placed last, or -1 before any was.</summary>
        public int Slot { get; set; } = -1;

        /// <summary>The layers of each kind of ground of the piece that it was placed from, and none for that of regions that are not there.</summary>
        public uint[] Layers { get; private set; } = [];

        public uint LayersOf(int area) => Layers[_grounds.KindOf(area)];

        public GroundKind KindOf(int area) => Piece.Builder.Kinds[_grounds.KindOf(area)];

        /// <summary>What a metre of each kind of ground of its piece costs, while any ground in play has a price.</summary>
        public float[] Costs { get; set; } = [];

        public float CostOf(int area) => Costs[_grounds.KindOf(area)];

        /// <summary>Whether the tile of another piece is this one, built together with it.</summary>
        public bool IsSharedWith(NavigationMesh piece, int local)
        {
            // The version with both.
            int slot = piece.Builder.FindSlot(local, IsOneOfThem);
            int ownSlot = Piece.Builder.FindSlot(Local, IsOneOfThem);
            return piece.Builder.RegionsInSlot(slot).SequenceEqual(Piece.Builder.RegionsInSlot(ownSlot))
                && piece.Builder.RegionsInSlot(slot).Contains(Piece.Region)
                && piece.Tiles[slot]?.PolygonCount == Piece.Tiles[ownSlot]?.PolygonCount
                && piece.Builder.PreparedInSlot(slot).SequenceEqual(Piece.Builder.PreparedInSlot(ownSlot));

            bool IsOneOfThem(string region) => region == piece.Region || region == Piece.Region;
        }

        /// <summary>Whether the ground of a region that has it is there.</summary>
        public bool IsOpen => _holders.Exists(static holder => holder.IsOpen);

        /// <summary>Lets a region have it whose ground is not there yet.</summary>
        public void Hold(NavigationMesh piece, int local)
        {
            _holders.Add((piece, local, false));
            if (Layers.Length == 0)
            {
                UpdateLayers();
            }
        }

        /// <summary>The ground of a region that has it is there now.</summary>
        public void Open(NavigationMesh piece)
        {
            int index = _holders.FindIndex(holder => holder.Piece == piece);
            _holders[index] = _holders[index] with { IsOpen = true };
            UpdateLayers();
        }

        /// <returns>Whether no region has it any more.</returns>
        /// <param name="piece">Of the region that goes.</param>
        /// <param name="isOutdated">Whether it has to be placed again from another piece, which numbers the kinds of ground in its own way.</param>
        public bool LetGo(NavigationMesh piece, out bool isOutdated)
        {
            isOutdated = Piece == piece && _holders.Count > 1;
            _holders.RemoveAll(holder => holder.Piece == piece);
            if (_holders.Count == 0)
            {
                return true;
            }
            UpdateLayers();
            return false;
        }

        private void UpdateLayers()
        {
            TileBuilder builder = (_placedFrom ?? Piece).Builder;
            Layers = !Piece.Builder.IsShared(Local)
                ? IsOpen ? builder.Layers : builder.NoLayers
                : [.. builder.Kinds.Select(kind => _holders.Exists(holder => holder.IsOpen && holder.Piece.Region == builder.RegionOf(kind)) ? kind.Layers : 0)];
        }

        public long Reference { get; set; }

        /// <summary>What <see cref="BordersOf"/> found, while it holds.</summary>
        public List<(int Polygon, int OtherTile, int OtherPolygon)> Borders { get; } = [];

        public bool HasBorders { get; set; }

        /// <summary>Counts how often ground of it opened or closed.</summary>
        public int Closings { get; private set; }

        /// <summary>The boxes on the tile that nothing prepared.</summary>
        public Dictionary<ulong, NavigationObstacle> Boxes { get; } = [];

        public bool IsClosed(int area) => _isClosed[area - 1];

        /// <summary>What it is placed with.</summary>
        public void SetGrounds(TileAreas grounds, Dictionary<ulong, int> closers)
        {
            _grounds = grounds;
            _isClosed = new bool[grounds.Count];
            (_placedFrom, _placedLocal) = (Piece, Local);
            UpdateLayers();
            UpdateClosed(closers);
        }

        /// <summary>Works out which ground of it is closed.</summary>
        /// <param name="closers">The prepared obstacles that are closed.</param>
        public void UpdateClosed(Dictionary<ulong, int> closers)
        {
            bool hasChanged = false;
            for (int index = 0; index < _isClosed.Length; index++)
            {
                bool isClosed = IsClosedBy(_grounds.MarksOf(index + 1), closers);
                hasChanged |= isClosed != _isClosed[index];
                _isClosed[index] = isClosed;
            }
            Closings += hasChanged ? 1 : 0;
        }

        // A floor that is away closes the ground around it, unless one that takes turns with it is there and about as wide. What belongs only to floors is open while one of them is there.
        private bool IsClosedBy(ReadOnlySpan<int> marks, Dictionary<ulong, int> closers)
        {
            NavigationMesh piece = _placedFrom!;
            ReadOnlySpan<ulong> prepared = piece.Builder.PreparedIn(_placedLocal);
            (bool isLeftOpen, bool isOnlyOfFloors, bool isFloorThere) = (true, false, false);
            foreach (int mark in marks)
            {
                if (mark == TileAreas.ClosedByBox)
                {
                    return true;
                }
                if (mark == TileAreas.OtherGround)
                {
                    isOnlyOfFloors = false;
                    continue;
                }
                if (TileAreas.IsNear(mark))
                {
                    continue;
                }
                ulong key = prepared[TileAreas.PlaceOf(mark)];
                bool isAway = closers.ContainsKey(key);
                if (TileAreas.IsFloor(mark))
                {
                    isOnlyOfFloors = true;
                    isFloorThere |= !isAway;
                }
                else if (isAway)
                {
                    if (!piece.Geometry.Turns.TryGetValue(key, out TurnFloor? floor))
                    {
                        return true;
                    }
                    isLeftOpen &= IsOneThere(floor.With, marks, prepared, closers);
                }
            }
            return !(isFloorThere || (isLeftOpen && !isOnlyOfFloors));
        }

        private static bool IsOneThere(ulong[] floors, ReadOnlySpan<int> marks, ReadOnlySpan<ulong> prepared, Dictionary<ulong, int> closers)
        {
            foreach (int mark in marks)
            {
                if (mark is not (TileAreas.ClosedByBox or TileAreas.OtherGround) && !TileAreas.IsFloor(mark) && prepared[TileAreas.PlaceOf(mark)] is ulong key && !closers.ContainsKey(key)
                    && Array.IndexOf(floors, key) >= 0)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
