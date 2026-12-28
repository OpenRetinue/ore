// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using DotRecast.Core;
using DotRecast.Core.Numerics;
using DotRecast.Detour;
using static Ore.Navigation.DotRecast.RcVectors;

namespace Ore.Navigation.DotRecast;

/// <summary>
/// A navigator on a <see cref="NavigationMesh"/>. All ground is one region, and every path is found in one go. It is
/// for one thread at a time.
/// </summary>
/// <remarks>
/// <see cref="FindEdges"/> looks at the 32 nearest polygons and returns at most 64 edges, however many fit.
/// </remarks>
public sealed class DotRecastNavigator : INavigator
{
    // How far above or below a point its ground may be.
    private const float HeightReach = 1;

    // Walls and closed ground are wider than this, so a walk may skip it where rounding ends a ray at a corner.
    private const float SkippedGap = 0.05f;

    // A walker that stops at an obstacle is outside it, so that it cannot cross it from there.
    private const float LeastGapToObstacle = 0.01f;

    // A line along the border of two terrains can be read as on either, so it is also looked at from this far on each side.
    private const float BesideBorder = 0.02f;

    private const float ShortestSkip = 0.01f;

    // How far a skip of the longest kind may go aside.
    private const float MaxStray = 0.03f;
    private const int MaxEdgesOfPolygon = 12;

    // In polygons. What can be reached is looked through as a whole if it is no more, and the ground near the goals otherwise.
    private const int SmallRoom = 128;

    private readonly NavigationMeshSettings _settings;
    private readonly Ground _ground;
    private readonly List<NavigationAgentType> _agentTypes = [];
    private readonly GroundFilter _anyGround;
    private readonly GroundFilter _standing;
    private readonly GroundFilter _leaving;
    private readonly GroundFilter _path;
    private readonly PathSearch _search;
    private readonly List<NavigationPlace> _withHeights = [];
    private readonly Dictionary<(Vector3 Position, uint Layers, bool IncludesClosed), (long Polygon, RcVec3f Point)> _grounds = [];
    private long _groundsVersion = -1;

    // Few walk on a deck at once.
    private int MostGrounds { get; init; } = 4096;

    private readonly List<NearGoal> _nearGoals = [];
    private readonly List<long> _reachable = [];

    // Those that are not in use, with their memory.
    private readonly Stack<SharedPathSearch> _freeSearches = new();
    private SharedPathSearch? _shared;

    /// <summary>A navigator on the ground of a level, or with the ground of one region to begin with. With that of a level it has room for no more tiles than those.</summary>
    public DotRecastNavigator(NavigationMesh mesh)
        : this(mesh.Settings, mesh.Region.Length == 0 ? Ground.ForOnly(mesh) : new(mesh.Settings, mesh.Builder.Grid.Origin)) => _ground.Add(mesh);

    /// <summary>A navigator without ground, to which <see cref="Add"/> brings the regions of a world.</summary>
    public DotRecastNavigator(NavigationMeshSettings settings)
        : this(settings, new Ground(settings, Vector3.Zero))
    {
    }

    private DotRecastNavigator(NavigationMeshSettings settings, Ground ground)
    {
        _settings = settings;
        _ground = ground;
        _anyGround = new(_ground) { IncludesClosed = true };
        _standing = new(_ground);
        _leaving = new(_ground);
        _path = new(_ground);
        _search = new(_ground);
    }

    /// <inheritdoc />
    public long Revision => _ground.Revision;

    /// <inheritdoc />
    public long Additions => _ground.Additions;

    /// <inheritdoc />
    public long CostChanges => _ground.CostChanges;

    /// <inheritdoc />
    public long VisitedNodes => _search.VisitedNodes;

    /// <inheritdoc />
    public IReadOnlyCollection<string> Pieces => _ground.Pieces;

    /// <inheritdoc />
    public IReadOnlyCollection<string> Terrains => _ground.Terrains;

    /// <inheritdoc />
    /// <exception cref="ArgumentOutOfRangeException">The cost is below 1 or not finite.</exception>
    public void SetTerrainCost(string terrain, float cost)
    {
        ArgumentException.ThrowIfNullOrEmpty(terrain);
        if (!(cost >= 1 && float.IsFinite(cost)))
        {
            throw new ArgumentOutOfRangeException(nameof(cost), cost, "Ground costs at least its length.");
        }
        _ground.SetCost(terrain, cost);
    }

    /// <inheritdoc />
    public bool IsLoaded(Vector3 point) => _ground.IsLoaded(point);

    private RcVec3f LevelCorner => Of(_ground.Min);

    private float LevelSize => _ground.IsEmpty ? 0 : Vector3.Distance(_ground.Min, _ground.Max);

    /// <summary>
    /// Brings the ground of a region. Its tiles join those of its neighbours, and obstacles that were set or closed meanwhile count on it.
    /// Placing it takes little, since it was built ahead; reading it from a file can be done on another thread.
    /// </summary>
    /// <remarks>Do it between steps, with <c>World.ChangeGround</c> where there is a world.</remarks>
    /// <exception cref="ArgumentException">The ground of this region is there already, or it was built with other settings or on another
    /// grid, or it lies in a tile that other ground has.</exception>
    /// <exception cref="InvalidOperationException">With it, more than 16,384 tiles would be loaded at once, about 1 km² at tiles of 8 m, or more than
    /// a navigator has room for that began with the ground of a level. That limits what is loaded, not the size of a world.</exception>
    public void Add(NavigationMesh piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        _ground.Add(piece);
    }

    /// <summary>
    /// Places some of the tiles of a region ahead of <see cref="Add"/>, so that this has less to do. Until then nobody sees anything of the region: it is not among
    /// <see cref="Pieces"/>, and no path leads onto it. Call it in several steps for a large region, and then <see cref="Add"/>, which opens all of its ground at once. If the
    /// region is no longer wanted, <see cref="Remove"/> takes the tiles away.
    /// </summary>
    /// <remarks>As for <see cref="Add"/>, do it between steps.</remarks>
    /// <param name="piece">The ground of the region.</param>
    /// <param name="mostTiles">How many tiles to place at most. The first call for a region also checks all of its tiles.</param>
    /// <returns>Whether all are placed.</returns>
    /// <exception cref="ArgumentException">As for <see cref="Add"/>, or other ground of this region is on its way.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The number is not above 0.</exception>
    /// <exception cref="InvalidOperationException">As for <see cref="Add"/>.</exception>
    public bool AddAhead(NavigationMesh piece, int mostTiles)
    {
        ArgumentNullException.ThrowIfNull(piece);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mostTiles);
        return _ground.AddAhead(piece, mostTiles);
    }

    /// <summary>Takes away the ground of a region. Paths across it no longer hold. One that <see cref="AddAhead"/> has only begun is given up.</summary>
    /// <returns>Whether it was there or had been begun.</returns>
    public bool Remove(string region) => _ground.Remove(region);

    // The mesh is cut into cells, so its border can be this far from the true one.
    private float SideReach => _settings.CellSize * 1.5f;

    /// <inheritdoc />
    public int AddAgentType(NavigationAgentType agentType)
    {
        if (!(agentType.Radius <= _settings.AgentRadius && agentType.Height <= _settings.AgentHeight))
        {
            throw new ArgumentException(
                $"The mesh was built for walkers of radius {_settings.AgentRadius} and height {_settings.AgentHeight}, "
                + $"which is too small for {agentType}.",
                nameof(agentType));
        }
        int known = _agentTypes.IndexOf(agentType);
        if (known >= 0)
        {
            return known;
        }
        _agentTypes.Add(agentType);
        return _agentTypes.Count - 1;
    }

    /// <inheritdoc />
    public bool TryLocate(int agentType, NavigationPlace place, out NavigationPlace ground)
    {
        CheckFinite(place.Position);
        _ = _agentTypes[agentType];
        _ground.Update();
        bool isFound = TryFindGround(place.Position, _anyGround, out _, out RcVec3f point);
        ground = isFound ? PlaceAt(point) : default;
        return isFound;
    }

    /// <inheritdoc />
    public string? GetTerrain(NavigationPlace place)
    {
        CheckFinite(place.Position);
        if (_ground.Terrains.Count == 0)
        {
            return null;
        }
        _ground.Update();
        if (!TryFindGround(place.Position, _anyGround, out long polygon, out RcVec3f point))
        {
            return null;
        }
        // Paths run along the edges of dear ground, and a walker on one is not to be slowed by it.
        polygon = _ground.Query.FindCheapest(polygon, Of(point), BesideBorder, _anyGround);
        _ground.Mesh.GetTileAndPolyByRefUnsafe(polygon, out DtMeshTile tile, out DtPoly ground);
        return _ground.TerrainOf(tile, ground);
    }

    /// <inheritdoc />
    public bool CanStand(int agentType, NavigationPlace place, float radius)
    {
        CheckLength(radius);
        // The mesh already keeps the radius of its largest walker from walls.
        return IsFreeAround(agentType, place, radius - _settings.AgentRadius);
    }

    /// <inheritdoc />
    public bool IsOpen(int agentType, NavigationPlace place, float radius)
    {
        CheckLength(radius);
        return IsFreeAround(agentType, place, radius);
    }

    private bool IsFreeAround(int agentType, NavigationPlace place, float distance)
    {
        CheckFinite(place.Position);
        _ground.Update();
        _standing.Layers = _agentTypes[agentType].StandingLayers;
        if (!TryFindGround(place.Position, _standing, out long polygon, out RcVec3f point)
            || Horizontal(point, Of(place.Position)) > PathSearch.CloseEnough)
        {
            return false;
        }
        if (distance <= 0)
        {
            return true;
        }
        _ground.Query.FindDistanceToWall(polygon, point, distance, _standing, out float free, out _, out _);
        return free >= distance;
    }

    /// <inheritdoc />
    public bool CanReach(int agentType, NavigationPlace start, NavigationPlace goal, float range)
    {
        CheckFinite(start.Position);
        CheckFinite(goal.Position);
        CheckLength(range);
        return TryStart(agentType, start.Position, out _, out _)
            && TryFindGoal(goal.Position, range, start: null, out _);
    }

    /// <inheritdoc />
    public bool TryFindNearestReachable(int agentType, NavigationPlace start, NavigationPlace wanted, float within, out NavigationPlace found)
    {
        CheckFinite(start.Position);
        CheckFinite(wanted.Position);
        CheckLength(within);
        found = default;
        if (!TryStart(agentType, start.Position, out long polygon, out _))
        {
            return false;
        }
        FindNearGoals([wanted], polygon, within);
        NearGoal goal = _nearGoals[0];
        if (goal.Polygon == 0 || ExactDistance(goal.Position, goal.Point) > within)
        {
            return false;
        }
        found = PlaceAt(goal.Point);
        return true;
    }

    /// <inheritdoc />
    public bool TryFindNearestGround(int agentType, NavigationPlace wanted, float within, out NavigationPlace found)
    {
        CheckFinite(wanted.Position);
        CheckLength(within);
        _ground.Update();
        _standing.Layers = _agentTypes[agentType].StandingLayers;
        NearestGround nearest = new(_ground.Query, Of(wanted.Position), straightReach: 0, mostAbove: HeightReach);
        _ground.QueryNear(Of(wanted.Position), within, within, _standing, ref nearest);
        bool isFound = nearest.Polygon != 0 && nearest.Distance <= within;
        found = isFound ? PlaceAt(nearest.Point) : default;
        return isFound;
    }

    /// <inheritdoc />
    public bool TryFindGroundBelow(int agentType, NavigationPlace place, float depth, out NavigationPlace ground)
    {
        CheckFinite(place.Position);
        CheckLength(depth);
        _ground.Update();
        _standing.Layers = _agentTypes[agentType].StandingLayers;
        GroundBelow below = new(_ground.Query, Of(place.Position), place.Position.Y - depth, place.Position.Y + HeightReach);
        float half = (depth + HeightReach) / 2;
        Vector3 middle = place.Position with { Y = place.Position.Y + HeightReach - half };
        _ground.QueryNear(Of(middle), SideReach, half, _standing, ref below);
        ground = below.Point is { } point ? PlaceAt(point) : default;
        return below.Point is not null;
    }

    /// <summary>Whether many who go to the same ground share one search. Their ways can then be a little longer or shorter than those that each would find alone.</summary>
    public bool SharesSearches { get; init; } = true;

    /// <inheritdoc />
    public long FindSharedGoal(int agentType, NavigationPlace goal, float range)
    {
        CheckFinite(goal.Position);
        CheckLength(range);
        if (!SharesSearches)
        {
            return 0;
        }
        _ground.Update();
        _standing.Layers = _agentTypes[agentType].PathLayers;
        RcVec3f center = TryFindGround(goal.Position, _anyGround, out _, out RcVec3f under) ? under : Of(goal.Position);
        NearestGround nearest = _ground.FindNearest(center, Math.Max(range, SideReach), Math.Max(range, HeightReach), _standing);
        return nearest.Polygon != 0 && IsAtGoal(nearest, center, range) ? nearest.Polygon : 0;
    }

    /// <inheritdoc />
    public ISharedPathSearch? BeginSharedSearch(int agentType, long goal)
    {
        ArgumentOutOfRangeException.ThrowIfZero(goal);
        _ground.Update();
        if (!_freeSearches.TryPop(out SharedPathSearch? search))
        {
            search = new(this, _ground);
        }
        search.Begin(agentType, _agentTypes[agentType].PathLayers, goal);
        return search;
    }

    // Whether the ways of a shared search can lead from a place. One in another part of the ground would look through all of its own in vain.
    internal bool TryStartShared(int agentType, NavigationPlace start, long goal, out long polygon)
    {
        CheckFinite(start.Position);
        if (!TryStart(agentType, start.Position, out polygon, out _) || _path.IsLeaving)
        {
            return false;
        }
        _ground.Mesh.GetTileAndPolyByRefUnsafe(goal, out DtMeshTile tile, out DtPoly ground);
        return _path.PassFilter(goal, tile, ground);
    }

    internal void CountNodes(long nodes) => _search.CountNodes(nodes);

    internal void TakeBack(SharedPathSearch search) => _freeSearches.Push(search);

    /// <inheritdoc />
    public PathResult FindPath(in PathRequest request, List<NavigationPlace> corners)
    {
        CheckFinite(request.Start.Position);
        foreach (NavigationPlace goal in request.Goals)
        {
            CheckFinite(goal.Position);
        }
        CheckLength(request.Range);
        CheckLength(request.MaxLength);
        corners.Clear();
        _shared = request.SharedSearch as SharedPathSearch;
        if (!TryStart(request.AgentType, request.Start.Position, out long startPolygon, out RcVec3f start))
        {
            return new(PathStatus.NoGroundAtStart, -1, 0, 0);
        }

        PathResult best = new(PathStatus.NoGroundAtGoal, -1, 0, 0);
        for (int i = 0; i < request.Goals.Length; i++)
        {
            Vector3 position = request.Goals[i].Position;
            if (!TryFindGoal(position, request.Range, request.Start.Position, out Goal goal))
            {
                if (best.Goal < 0 && HasGround(request.AgentType, position, request.Range))
                {
                    best = best with { Status = PathStatus.NoWay };
                }
                continue;
            }
            if (best.Goal >= 0
                && request.GoalChoice == GoalChoice.ShortestWalk
                && RcVec3f.Distance(start, goal.Center) - goal.Reach(request.Range) is float least
                && least >= best.Cost
                && (best.Status == PathStatus.Found || least > request.MaxLength))
            {
                continue;
            }
            if (!TrySearch(request.Start.Position, startPolygon, start, goal.Polygon, goal.Point))
            {
                best = best.Goal < 0 ? best with { Status = PathStatus.NoWay } : best;
                continue;
            }
            float length = _search.TrimToRange(goal.Center, request.Range);
            float cost = length + _search.GetExtraCost();
            PathStatus status = length <= request.MaxLength ? PathStatus.Found : PathStatus.TooLong;
            bool isBetter = best.Goal < 0
                || (status == PathStatus.Found && best.Status == PathStatus.TooLong)
                || (request.GoalChoice == GoalChoice.ShortestWalk && status == best.Status && cost < best.Cost);
            if (isBetter)
            {
                best = new(status, i, length, cost);
                _search.CopyTo(corners);
            }
            if (status == PathStatus.Found && request.GoalChoice == GoalChoice.FirstInOrder)
            {
                break;
            }
        }

        if (best.Goal < 0 && request.AllowNearestReachable && request.Goals.Length > 0)
        {
            best = FindNearestReachable(request, startPolygon, start);
            best = best.Length > request.MaxLength ? best with { Status = PathStatus.TooLong } : best;
            _search.CopyTo(corners);
        }
        TrimToLength(corners, request.MaxLength);
        return best;
    }

    /// <inheritdoc />
    public bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners)
    {
        foreach (NavigationPlace corner in corners)
        {
            CheckFinite(corner.Position);
        }
        if (corners.IsEmpty || !TryStart(agentType, corners[0].Position, out _, out _))
        {
            return false;
        }
        if (CrossesObstacle(corners))
        {
            return false;
        }
        for (int i = 1; i < corners.Length; i++)
        {
            Vector3 end = corners[i].Position;
            Vector3 reached = Walk(corners[i - 1].Position, end, _path);
            // A corner can lie above or below its ground, so the line is compared with that ground. It can lead below a low floor.
            (float height, float most) = TryFindGround(end, _anyGround, out _, out RcVec3f ground) ? (ground.Y, PathSearch.MaxHeightError) : (end.Y, HeightReach);
            if (Horizontal(Of(reached), Of(end)) > SkippedGap || Math.Abs(reached.Y - height) > most)
            {
                return false;
            }
        }
        return true;
    }

    /// <inheritdoc />
    public bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners, out float cost)
    {
        cost = 0;
        if (!IsClear(agentType, corners))
        {
            return false;
        }
        for (int i = 1; i < corners.Length; i++)
        {
            (Vector3 from, Vector3 to) = (corners[i - 1].Position, corners[i].Position);
            cost += Vector3.Distance(from, to) + (_ground.HasCosts ? ExtraCostOfLine(from, to) : 0);
        }
        return true;
    }

    /// <inheritdoc />
    public void AddHeights(int agentType, List<NavigationPlace> corners)
    {
        _withHeights.Clear();
        for (int i = 0; i < corners.Count; i++)
        {
            NavigationPlace end = corners[i];
            CheckFinite(end.Position);
            if (i > 0
                && TryStart(agentType, corners[i - 1].Position, out long polygon, out RcVec3f from)
                && _search.CastRay(polygon, from, Of(end.Position), _path, out long last, out int count) >= 1
                && count > 0)
            {
                _search.FindCorners(from, Of(end.Position), count, last, withHeights: true);
                for (int corner = 1; corner < _search.Corners.Count - 1; corner++)
                {
                    _withHeights.Add(_search.Corners[corner]);
                }
                end = end with { Position = end.Position with { Y = _search.Corners[^1].Position.Y } };
            }
            _withHeights.Add(end);
        }
        corners.Clear();
        corners.AddRange(_withHeights);
    }

    /// <inheritdoc />
    public NavigationPlace MoveAlong(int agentType, NavigationPlace start, Vector3 target)
    {
        CheckFinite(start.Position);
        CheckFinite(target);
        _ground.Update();
        uint layers = _agentTypes[agentType].StandingLayers;
        if (!TryFindGroundOfWalker(start.Position, layers, out long polygon, out _))
        {
            return start;
        }
        _ground.Mesh.GetTileAndPolyByRefUnsafe(polygon, out DtMeshTile tile, out DtPoly ground);
        if (_standing.Allows(tile, ground))
        {
            return PlaceAt(Walk(start.Position, target, _standing));
        }
        return PlaceAt(LeaveClosedGround(start.Position, polygon, layers, target));
    }

    private Vector3 LeaveClosedGround(Vector3 from, long polygon, uint layers, Vector3 target)
    {
        _leaving.Layers = layers;
        _leaving.ReachFrom(polygon, _ground.LabelsFor(layers));
        Vector3 reached = Walk(from, target, _leaving);
        float share = _ground.ShareBeforeObstacles(from, reached);
        return share < 1 ? Walk(from, BeforeObstacle(from, reached, share), _leaving) : reached;
    }

    /// <inheritdoc />
    public int FindEdges(int agentType, NavigationPlace place, float radius, Span<GroundEdge> edges)
    {
        CheckFinite(place.Position);
        CheckLength(radius);
        _ground.Update();
        _standing.Layers = _agentTypes[agentType].StandingLayers;
        if (!TryFindGround(place.Position, _standing, out long start, out RcVec3f center))
        {
            return 0;
        }
        const int MaxPolygons = 32;
        Span<long> polygons = stackalloc long[MaxPolygons];
        Span<long> parents = stackalloc long[MaxPolygons];
        Span<float> costs = stackalloc float[MaxPolygons];
        _ground.Query.FindPolysAroundCircle(
            start, center, radius, _standing, polygons, parents, costs, out int polygonCount, MaxPolygons);

        Span<RcSegmentVert> borders = stackalloc RcSegmentVert[MaxEdgesOfPolygon * 2];
        Span<float> distances = stackalloc float[Math.Min(edges.Length, 64)];
        int count = 0;
        foreach (long polygon in polygons[..polygonCount])
        {
            int borderCount = 0;
            _ground.Query.GetPolyWallSegments(polygon, _standing, borders, default, ref borderCount, borders.Length);
            foreach (RcSegmentVert border in borders[..borderCount])
            {
                GroundEdge edge = new(Of(border.vmin), Of(border.vmax));
                float distance = HorizontalDistance(Of(center), edge);
                if (distance <= radius)
                {
                    count = InsertByDistance(edge, distance, edges, distances, count);
                }
            }
        }
        return count;
    }

    /// <inheritdoc />
    public void FindLines(Vector3 middle, float radius, List<GroundLine> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        CheckFinite(middle);
        CheckLength(radius);
        found.Clear();
        // Without an update: when a tile is built again decides between paths of the same length, so to look would change the play.
        _ground.FindLines(middle, radius, _anyGround, found);
    }

    /// <inheritdoc />
    public bool SetObstacle(ulong key, in NavigationObstacle obstacle)
    {
        Vector3 size = obstacle.Size;
        if (!(size.X >= 0 && size.Y >= 0 && size.Z >= 0)
            || !float.IsFinite(obstacle.YawRadians + Vector3.Dot(size, Vector3.One))
            || !float.IsFinite(Vector3.Dot(obstacle.Center, Vector3.One)))
        {
            throw new ArgumentException(
                $"An obstacle is finite and has no negative size: {obstacle}.", nameof(obstacle));
        }
        return _ground.SetBox(key, obstacle);
    }

    /// <inheritdoc />
    public bool RemoveObstacle(ulong key) => _ground.RemoveBox(key);

    /// <inheritdoc />
    public void SetClosed(ulong key, bool closed) => _ground.SetClosed(key, closed);

    /// <inheritdoc />
    public DeckGround? FindDeck(ulong key) => _ground.FindDeck(key);

    /// <inheritdoc />
    public INavigator? MakeDeck(ulong shape)
    {
        if (_ground.FindMeshOfDeck(shape) is not { } mesh)
        {
            return null;
        }
        DotRecastNavigator deck = new(mesh) { MostGrounds = 256 };
        deck._agentTypes.AddRange(_agentTypes);
        deck._grounds.EnsureCapacity(deck.MostGrounds);
        return deck;
    }

    private static void CheckFinite(Vector3 position)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
        {
            throw new ArgumentException($"A position is finite: {position}.", nameof(position));
        }
    }

    private static void CheckLength(float length)
    {
        if (!(length >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(length), length, "A length is a number and not negative.");
        }
    }

    // Keeps the direction of a point that is too far away to calculate with.
    private static RcVec3f Nearer(RcVec3f point, RcVec3f center, float farthest)
    {
        RcVec3f way = point - center;
        float largest = Math.Max(Math.Abs(way.X), Math.Max(Math.Abs(way.Y), Math.Abs(way.Z)));
        return largest <= farthest ? point : center + (way * (farthest / largest));
    }

    private static double ExactDistance(Vector3 a, RcVec3f b)
    {
        double x = (double)a.X - b.X;
        double y = (double)a.Y - b.Y;
        double z = (double)a.Z - b.Z;
        return Math.Sqrt((x * x) + (y * y) + (z * z));
    }

    internal static float HorizontalDistance(Vector3 point, GroundEdge edge)
    {
        Vector3 along = edge.End - edge.Start;
        along.Y = 0;
        float share = along == Vector3.Zero
            ? 0
            : Math.Clamp(Vector3.Dot(point - edge.Start, along) / along.LengthSquared(), 0, 1);
        return Horizontal(Of(point), Of(edge.Start + (along * share)));
    }

    private static int InsertByDistance(
        GroundEdge edge, float distance, Span<GroundEdge> edges, Span<float> distances, int count)
    {
        int at = count;
        while (at > 0 && distances[at - 1] > distance)
        {
            at--;
        }
        if (at == distances.Length)
        {
            return count;
        }
        int kept = Math.Min(count, distances.Length - 1);
        edges[at..kept].CopyTo(edges[(at + 1)..]);
        distances[at..kept].CopyTo(distances[(at + 1)..]);
        edges[at] = edge;
        distances[at] = distance;
        return kept + 1;
    }

    private static void TrimToLength(List<NavigationPlace> corners, float maxLength)
    {
        for (int i = 1; i < corners.Count; i++)
        {
            Vector3 start = corners[i - 1].Position;
            Vector3 end = corners[i].Position;
            float length = Vector3.Distance(start, end);
            if (length > maxLength)
            {
                corners[i] = corners[i] with { Position = Vector3.Lerp(start, end, maxLength / length) };
                corners.RemoveRange(i + 1, corners.Count - i - 1);
                return;
            }
            maxLength -= length;
        }
    }

    private bool TryFindGround(Vector3 position, GroundFilter filter, out long polygon, out RcVec3f point)
    {
        (polygon, point) = FindGround(position, filter);
        return polygon != 0
            && Horizontal(point, Of(position)) <= SideReach
            && Math.Abs(point.Y - position.Y) <= HeightReach;
    }

    // On the border of closed ground both polygons are equally near. Whoever may stand there is not on the closed one.
    private bool TryFindGroundOfWalker(Vector3 position, uint layers, out long polygon, out RcVec3f point)
    {
        if (!TryFindGround(position, _anyGround, out polygon, out point))
        {
            return false;
        }
        _standing.Layers = layers;
        _ground.Mesh.GetTileAndPolyByRefUnsafe(polygon, out DtMeshTile tile, out DtPoly ground);
        if (!_standing.Allows(tile, ground)
            && TryFindGround(position, _standing, out long open, out RcVec3f beside)
            && Horizontal(beside, point) <= PathSearch.CloseEnough
            && Math.Abs(beside.Y - point.Y) <= PathSearch.MaxHeightError)
        {
            (polygon, point) = (open, beside);
        }
        return true;
    }

    // A walker asks for the ground under the same point several times in a step, and the answer is the same until the ground
    // changes. Only filters whose answer depends on nothing but their layers and the ground are remembered.
    private (long Polygon, RcVec3f Point) FindGround(Vector3 position, GroundFilter filter)
    {
        bool remembers = filter == _anyGround || filter == _standing;
        if (_groundsVersion != _ground.Version || _grounds.Count >= MostGrounds)
        {
            _grounds.Clear();
            _groundsVersion = _ground.Version;
        }
        (Vector3, uint, bool) key = (position, filter.Layers, filter.IncludesClosed);
        if (remembers && _grounds.TryGetValue(key, out (long Polygon, RcVec3f Point) known))
        {
            return known;
        }
        NearestGround nearest = _ground.FindNearest(Of(position), SideReach, HeightReach, filter, HeightReach);
        if (remembers)
        {
            // All of it at once, since a dictionary that doubles would do so in some later step.
            _grounds.EnsureCapacity(MostGrounds);
            _grounds[key] = (nearest.Polygon, nearest.Point);
        }
        return (nearest.Polygon, nearest.Point);
    }

    // Afterwards the path filter holds what the walker can reach.
    private bool TryStart(int agentType, Vector3 position, out long polygon, out RcVec3f point)
    {
        _ground.Update();
        uint layers = _agentTypes[agentType].PathLayers;
        if (!TryFindGroundOfWalker(position, layers, out polygon, out point))
        {
            return false;
        }
        _path.Layers = layers;
        _path.ReachFrom(polygon, _ground.LabelsFor(layers));
        if (_path.IsLeaving)
        {
            _path.LeaveAroundObstacles(position);
        }
        return true;
    }

    // The reachable point nearest to the goal, if that is within range. A goal on closed ground, such as below a crate, has one on each side, so with a start the side
    // towards it comes first.
    private bool TryFindGoal(Vector3 position, float range, Vector3? start, out Goal goal)
    {
        bool hasGround = TryFindGround(position, _anyGround, out long polygon, out RcVec3f under);
        RcVec3f center = hasGround ? under : Of(position);
        NearestGround nearest = _ground.FindNearest(
            center, Math.Max(range, SideReach), Math.Max(range, HeightReach), _path);
        goal = new(nearest.Polygon, nearest.Point, center);
        if (nearest.Polygon == 0 || !IsAtGoal(nearest, center, range))
        {
            return false;
        }
        if (start is { } from && hasGround && range > nearest.Distance && nearest.Distance > PathSearch.CloseEnough
            && TryFindSideTowards(from, polygon, center, range, out NearestGround side))
        {
            goal = new(side.Polygon, side.Point, center);
        }
        return true;
    }

    // As near to a walker as it goes, within range and in a straight line on the ground from the goal, so that no wall is between. Across a corner of the closed ground that
    // is beside the line to the walker.
    private bool TryFindSideTowards(Vector3 start, long polygon, RcVec3f center, float range, out NearestGround side)
    {
        side = default;
        _ground.Mesh.GetTileAndPolyByRefUnsafe(polygon, out DtMeshTile tile, out DtPoly ground);
        if (!_ground.IsClosed(tile, ground))
        {
            return false;
        }
        const int Tries = 6;
        Vector3 from = Of(center);
        Vector3 end = LeaveClosedGround(from, polygon, _path.Layers, start);
        (float inRange, float beyond) = (0, 1);
        float most = Math.Min(1, range / Vector3.Distance(from, end));
        for (int index = 0; index < Tries && inRange < 1; index++)
        {
            float share = index == 0 ? 1 : (inRange + beyond) / 2;
            NearestGround found = _ground.FindNearest(Of(Vector3.Lerp(from, end, most * share)), range, Math.Max(range, HeightReach), _path);
            if (found.Polygon != 0 && RcVec3f.Distance(found.Point, center) <= range + PathSearch.CloseEnough
                && Horizontal(Of(LeaveClosedGround(from, polygon, _path.Layers, Of(found.Point))), found.Point) <= PathSearch.CloseEnough)
            {
                (side, inRange) = (found, share);
            }
            else
            {
                beyond = share;
            }
        }
        return inRange > 0;
    }

    private bool HasGround(int agentType, Vector3 position, float range)
    {
        _standing.Layers = _agentTypes[agentType].PathLayers;
        NearestGround nearest = _ground.FindNearest(
            Of(position), Math.Max(range, SideReach), Math.Max(range, HeightReach), _standing);
        return (nearest.Polygon != 0 && IsAtGoal(nearest, Of(position), range))
            || TryFindGround(position, _anyGround, out _, out _);
    }

    private bool IsAtGoal(NearestGround nearest, RcVec3f center, float range) =>
        nearest.Distance <= range
        || (Horizontal(nearest.Point, center) <= SideReach && Math.Abs(nearest.Point.Y - center.Y) <= HeightReach);

    private PathResult FindNearestReachable(in PathRequest request, long startPolygon, RcVec3f start)
    {
        FindNearGoals(request.GoalChoice == GoalChoice.FirstInOrder ? request.Goals[..1] : request.Goals, startPolygon, float.PositiveInfinity);
        int goalOfBest = -1;
        long best = 0;
        RcVec3f bestPoint = default;
        double bestDistance = double.PositiveInfinity;
        for (int i = 0; i < _nearGoals.Count; i++)
        {
            NearGoal goal = _nearGoals[i];
            double distance = ExactDistance(goal.Position, goal.Point);
            if (goal.Polygon != 0 && distance < bestDistance)
            {
                (goalOfBest, best, bestPoint, bestDistance) = (i, goal.Polygon, goal.Point, distance);
            }
        }
        if (goalOfBest < 0)
        {
            NearestGround own = _ground.FindNearest(start, SideReach, HeightReach, _path);
            (goalOfBest, best, bestPoint) = (0, own.Polygon, own.Point);
        }
        if (!TrySearch(request.Start.Position, startPolygon, start, best, bestPoint))
        {
            EndBeforeObstacle();
        }
        float length = _search.GetLength();
        return new(PathStatus.NearestReachable, goalOfBest, length, length + _search.GetExtraCost());
    }

    // For each goal the ground nearest to it that can be reached. What is farther from it than the limit may be missing.
    private void FindNearGoals(ReadOnlySpan<NavigationPlace> goals, long startPolygon, float within)
    {
        _nearGoals.Clear();
        foreach (NavigationPlace place in goals)
        {
            _nearGoals.Add(new(place.Position, Nearer(Of(place.Position), LevelCorner, 100 * LevelSize)));
        }
        NearestToGoals nearest = new(_ground.Query, _nearGoals);
        if (_path.TryListReachable(startPolygon, SmallRoom, _reachable))
        {
            foreach (long polygon in _reachable)
            {
                nearest.Consider(polygon);
            }
        }
        else
        {
            FindReachableNear(ref nearest, within);
        }
    }

    // Looks in ever larger boxes, in one around all goals as soon as those of each would overlap. What is found is the nearest only if it is no farther than a box
    // reaches.
    private void FindReachableNear(ref NearestToGoals nearest, float within)
    {
        RcVec3f low = _nearGoals[0].Near;
        RcVec3f high = low;
        float farthest = 0;
        foreach (NearGoal goal in _nearGoals)
        {
            low = RcVec3f.Min(low, goal.Near);
            high = RcVec3f.Max(high, goal.Near);
            farthest = Math.Max(farthest, LevelSize + RcVec3f.Distance(goal.Near, LevelCorner));
        }
        RcVec3f half = (high - low) * 0.5f;
        float apart = Math.Max(half.X, Math.Max(half.Y, half.Z));
        for (float reach = 2; ; reach *= 2)
        {
            if (apart <= reach)
            {
                _ground.QueryNear((low + high) * 0.5f, reach + apart, reach + apart, _path, ref nearest);
            }
            else
            {
                foreach (NearGoal goal in _nearGoals)
                {
                    _ground.QueryNear(goal.Near, reach, reach, _path, ref nearest);
                }
            }
            if (nearest.Distance <= reach || reach > farthest || reach >= within)
            {
                return;
            }
        }
    }

    // The closed ground of obstacles near each other is joined, so the way of a walker that leaves it could lead through all of them.
    private bool CrossesObstacle(ReadOnlySpan<NavigationPlace> corners)
    {
        for (int i = 1; _path.IsLeaving && i < corners.Length; i++)
        {
            if (_ground.ShareBeforeObstacles(corners[i - 1].Position, corners[i].Position) < 1)
            {
                return true;
            }
        }
        return false;
    }

    // Goes out to the nearest place first if an obstacle is in the way.
    private bool TrySearch(Vector3 from, long startPolygon, RcVec3f start, long goalPolygon, RcVec3f goal)
    {
        if (_shared is { IsCurrent: true } shared && shared.Goal == goalPolygon && !_path.IsLeaving && shared.Knows(startPolygon))
        {
            _search.TakeFrom(shared, startPolygon, start, goal);
        }
        else
        {
            _search.Search(_path, startPolygon, start, goalPolygon, goal);
        }
        if (!CrossesObstacle(CollectionsMarshal.AsSpan(_search.Corners)))
        {
            return true;
        }
        if (!_path.TryFindExit(from, goalPolygon, out long exit, out RcVec3f outside))
        {
            return false;
        }
        _path.HasLeft = true;
        _search.Search(_path, exit, outside, goalPolygon, goal);
        _path.HasLeft = false;
        _search.BeginAt(start, outside);
        return true;
    }

    private void EndBeforeObstacle()
    {
        for (int i = 1; _path.IsLeaving && i < _search.Corners.Count; i++)
        {
            Vector3 from = _search.Corners[i - 1].Position;
            float share = _ground.ShareBeforeObstacles(from, _search.Corners[i].Position);
            if (share < 1)
            {
                _search.Corners[i] = PlaceAt(BeforeObstacle(from, _search.Corners[i].Position, share));
                _search.Corners.RemoveRange(i + 1, _search.Corners.Count - i - 1);
            }
        }
    }

    private static Vector3 BeforeObstacle(Vector3 from, Vector3 to, float share) =>
        Vector3.Lerp(from, to, Math.Max(0, share - (LeastGapToObstacle / Horizontal(Of(from), Of(to)))));

    private float ExtraCostOfLine(Vector3 from, Vector3 to)
    {
        float least = 0;
        Walk(from, to, _path, ref least);
        float length = Horizontal(Of(from), Of(to));
        if (least == 0 || length == 0)
        {
            return 0;
        }
        Vector3 aside = new Vector3(to.Z - from.Z, 0, from.X - to.X) * (BesideBorder / length);
        for (int side = -1; side <= 1; side += 2)
        {
            float extra = 0;
            Vector3 end = to + (aside * side);
            Vector3 reached = Walk(from + (aside * side), end, _path, ref extra);
            least = Horizontal(Of(reached), Of(end)) <= PathSearch.CloseEnough ? Math.Min(least, extra) : least;
        }
        return least;
    }

    // Follows a straight line on the ground and returns the last point reached.
    private Vector3 Walk(Vector3 from, Vector3 to, GroundFilter filter)
    {
        float extraCost = float.NaN;
        return Walk(from, to, filter, ref extraCost);
    }

    // Adds what the line costs beyond its length, unless that is not a number.
    private Vector3 Walk(Vector3 from, Vector3 to, GroundFilter filter, ref float extraCost)
    {
        if (!TryFindGround(from, filter, out long polygon, out RcVec3f point))
        {
            return from;
        }
        RcVec3f target = Nearer(new(to.X, point.Y, to.Z), point, 2 * LevelSize);
        Line line = new(point, target, Horizontal(point, target));
        if (line.Length == 0)
        {
            return Of(point);
        }
        while (true)
        {
            target.Y = point.Y;
            float share = _search.CastRay(polygon, point, target, filter, out long last, out int count);
            RcVec3f reached = RcVec3f.Lerp(point, target, Math.Min(share, 1));
            _ground.Query.ClosestPointOnPoly(last, reached, out RcVec3f onGround, out _);
            reached.Y = onGround.Y;
            if (!float.IsNaN(extraCost) && count > 0)
            {
                ReadOnlySpan<DtStraightPath> points = _search.FindCrossings(point, reached, count);
                for (int i = 1; i < points.Length; i++)
                {
                    extraCost += _search.ExtraCostOf(points[i - 1], points[i]);
                }
            }
            if (share >= 1)
            {
                return Of(reached);
            }
            // A ray that ends at a corner can be drawn back behind its start.
            if (line.Along(reached) < line.Along(point))
            {
                reached = point;
            }

            // A path along a wall can lie a little outside the mesh, so the way goes on where there is ground beside
            // the line just ahead.
            float left = line.Length - line.Along(reached);
            if (left <= SkippedGap && TrySkip(line, reached, left, filter, out NearestGround next))
            {
                return Of(next.Point);
            }
            float gap = ShortestSkip;
            while (!TrySkip(line, reached, gap, filter, out next))
            {
                gap += ShortestSkip;
                if (gap > SkippedGap)
                {
                    return Of(reached);
                }
            }
            if (line.Along(next.Point) >= line.Length)
            {
                return Of(next.Point);
            }
            polygon = next.Polygon;
            point = next.Point;
        }
    }

    // Each skip has to lead on by a part of its length, so a walk ends. How far it may go aside is measured from the
    // line itself, or the walk would slide along a wall.
    private bool TrySkip(Line line, RcVec3f reached, float gap, GroundFilter filter, out NearestGround next)
    {
        const float LeastGain = 0.1f;
        float along = line.Along(reached);
        RcVec3f ahead = line.At(along + gap);
        ahead.Y = reached.Y;
        next = _ground.FindNearest(ahead, MaxStray, HeightReach, filter, HeightReach);
        return next.Polygon != 0
            && Horizontal(next.Point, ahead) <= gap * (MaxStray / SkippedGap)
            && line.Along(next.Point) >= along + (gap * LeastGain);
    }

    /// <param name="Polygon">Where the path ends.</param>
    /// <param name="Point">The reachable point nearest to the goal.</param>
    /// <param name="Center">The goal, on its ground if it has any.</param>
    private readonly record struct Goal(long Polygon, RcVec3f Point, RcVec3f Center)
    {
        /// <summary>How far from its centre a path to it may end.</summary>
        public float Reach(float range) => Math.Max(range, RcVec3f.Distance(Point, Center));
    }
}
