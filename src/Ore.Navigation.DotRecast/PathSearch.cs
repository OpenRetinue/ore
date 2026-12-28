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

/// <summary>Searches a way through the polygons and makes corners of it. It keeps the last one that it found.</summary>
internal sealed class PathSearch(Ground ground)
{
    public const float CloseEnough = 0.01f;

    // How far a straight part of a path may run above or below the ground, as over the top of a ramp.
    public const float MaxHeightError = 0.25f;

    // How far apart the heights within a polygon are taken.
    private const float HeightStep = 0.5f;

    // Detour also gives the points where a path crosses from one polygon to the next.
    private const int AllCrossings = 2;

    private readonly Ground _ground = ground;
    private long[] _polygons = new long[256];
    private DtStraightPath[] _straight = new DtStraightPath[64];
    private readonly List<DtStraightPath> _points = [];

    // The way as it was found, in pieces that each lie on one terrain: the length from above, and what it costs beyond its length.
    private readonly List<(float Length, float Extra)> _pieces = [];

    /// <summary>The way that was found last.</summary>
    public List<NavigationPlace> Corners { get; } = [];

    /// <summary>How many nodes all searches have looked at.</summary>
    public long VisitedNodes { get; private set; }

    /// <summary>Puts a straight part in front of the way, which costs its length alone.</summary>
    public void BeginAt(RcVec3f start, RcVec3f outside)
    {
        Corners.Insert(0, PlaceAt(start));
        _pieces.Insert(0, (Horizontal(start, outside), 0));
    }

    /// <summary>Takes the way that a shared search knows.</summary>
    public void TakeFrom(SharedPathSearch shared, long startPolygon, RcVec3f start, RcVec3f goal)
    {
        int count = shared.ListPolygons(startPolygon, start, ref _polygons);
        // To list and straighten the way of four polygons takes about as long as to look at one.
        VisitedNodes += 1 + (count / 4);
        FindCorners(start, goal, count, shared.Goal, withHeights: false);
    }

    public void CountNodes(long nodes) => VisitedNodes += nodes;

    public void Search(GroundFilter filter, long startPolygon, RcVec3f start, long goalPolygon, RcVec3f goal)
    {
        DtNavMeshQuery query = _ground.Query;
        query.InitSlicedFindPath(startPolygon, goalPolygon, start, goal, filter, 0);
        query.UpdateSlicedFindPath(int.MaxValue, out int visited);
        VisitedNodes += visited;
        // The search can be read only once. A way leads through nodes that were looked at, and the goal, so it has room.
        if (_polygons.Length < visited + 1)
        {
            _polygons = new long[BitOperations.RoundUpToPowerOf2((uint)visited + 1)];
        }
        query.FinalizeSlicedFindPath(_polygons, out int polygonCount, _polygons.Length);
        FindCorners(start, goal, polygonCount, goalPolygon, withHeights: false);
    }

    // The corners become those of the shortest way through the polygons that were found last.
    public void FindCorners(RcVec3f start, RcVec3f goal, int polygonCount, long goalPolygon, bool withHeights)
    {
        Span<DtStraightPath> points = FindCrossings(start, goal, polygonCount);
        PutOnGround(points, goalPolygon);
        ListPieces(points);
        if (withHeights)
        {
            AddHeightsWithin(points);
            points = CollectionsMarshal.AsSpan(_points);
        }
        TakeCorners(points, start);
    }

    // The corners of the shortest way through the polygons that were found last, and where it crosses from one to the next.
    public Span<DtStraightPath> FindCrossings(RcVec3f start, RcVec3f goal, int polygonCount)
    {
        int cornerCount;
        while (true)
        {
            DtStatus status = _ground.Query.FindStraightPath(
                start, goal, _polygons, polygonCount, _straight, out cornerCount, _straight.Length, AllCrossings);
            if (!status.Has(DtStatus.DT_BUFFER_TOO_SMALL) && cornerCount < _straight.Length)
            {
                break;
            }
            _straight = new DtStraightPath[_straight.Length * 2];
        }
        return _straight.AsSpan(0, cornerCount);
    }

    public float CastRay(long polygon, RcVec3f from, RcVec3f to, GroundFilter filter, out long last, out int count)
    {
        while (true)
        {
            DtStatus status = _ground.Query.Raycast(
                polygon, from, to, filter, out float share, out _, _polygons, out count, _polygons.Length);
            if (!status.Has(DtStatus.DT_BUFFER_TOO_SMALL) && count < _polygons.Length)
            {
                last = count > 0 ? _polygons[count - 1] : polygon;
                return share;
            }
            _polygons = new long[_polygons.Length * 2];
        }
    }

    private void ListPieces(ReadOnlySpan<DtStraightPath> points)
    {
        _pieces.Clear();
        for (int i = 1; _ground.HasCosts && i < points.Length; i++)
        {
            _pieces.Add((Horizontal(points[i - 1].pos, points[i].pos), ExtraCostOf(points[i - 1], points[i])));
        }
    }

    // What the way from a crossing to the next costs beyond its length.
    public float ExtraCostOf(DtStraightPath from, DtStraightPath to)
    {
        if (from.refs == 0)
        {
            return 0;
        }
        _ground.Mesh.GetTileAndPolyByRefUnsafe(from.refs, out DtMeshTile tile, out DtPoly polygon);
        return (_ground.CostOf(tile, polygon) - 1) * RcVec3f.Distance(from.pos, to.pos);
    }

    // The way may have been cut short since it was found.
    public float GetExtraCost()
    {
        if (_pieces.Count == 0)
        {
            return 0;
        }
        float left = 0;
        for (int i = 1; i < Corners.Count; i++)
        {
            left += Horizontal(Of(Corners[i - 1].Position), Of(Corners[i].Position));
        }
        float extra = 0;
        foreach ((float length, float ofPiece) in _pieces)
        {
            if (left < length)
            {
                return extra + (ofPiece * left / length);
            }
            extra += ofPiece;
            left -= length;
        }
        return extra;
    }

    // Detour gives a corner the height of the polygon's edge, which can be metres long and far from the ground.
    private void PutOnGround(Span<DtStraightPath> points, long goalPolygon)
    {
        foreach (ref DtStraightPath point in points)
        {
            // The last one comes without a polygon.
            long polygon = point.refs != 0 ? point.refs : goalPolygon;
            _ground.Query.ClosestPointOnPoly(polygon, point.pos, out RcVec3f ground, out _);
            point = new(new RcVec3f(point.pos.X, ground.Y, point.pos.Z), point.flags, point.refs);
        }
    }

    // A polygon can be metres long with a hill in it, which its borders do not show.
    private void AddHeightsWithin(ReadOnlySpan<DtStraightPath> points)
    {
        _points.Clear();
        for (int i = 0; i < points.Length; i++)
        {
            _points.Add(points[i]);
            if (i == points.Length - 1 || points[i].refs == 0 || IsLevel(points[i].refs))
            {
                continue;
            }
            int parts = (int)MathF.Ceiling(Horizontal(points[i].pos, points[i + 1].pos) / HeightStep);
            for (int part = 1; part < parts; part++)
            {
                RcVec3f between = RcVec3f.Lerp(points[i].pos, points[i + 1].pos, (float)part / parts);
                _ground.Query.ClosestPointOnPoly(points[i].refs, between, out RcVec3f ground, out _);
                _points.Add(new(new RcVec3f(between.X, ground.Y, between.Z), 0, points[i].refs));
            }
        }
    }

    // Whether no line within a polygon can be farther from its ground than a path may be.
    private bool IsLevel(long polygon)
    {
        _ground.Mesh.GetTileAndPolyByRefUnsafe(polygon, out DtMeshTile tile, out DtPoly ground);
        float low = float.PositiveInfinity;
        float high = float.NegativeInfinity;
        for (int vertex = 0; vertex < ground.vertCount; vertex++)
        {
            float height = tile.data.verts[(ground.verts[vertex] * 3) + 1];
            (low, high) = (Math.Min(low, height), Math.Max(high, height));
        }
        DtPolyDetail detail = tile.data.detailMeshes[ground.index];
        for (int vertex = 0; vertex < detail.vertCount; vertex++)
        {
            float height = tile.data.detailVerts[((detail.vertBase + vertex) * 3) + 1];
            (low, high) = (Math.Min(low, height), Math.Max(high, height));
        }
        return high - low <= MaxHeightError;
    }

    // Leaves out the points that lie on the straight line between those around them.
    private void TakeCorners(ReadOnlySpan<DtStraightPath> points, RcVec3f start)
    {
        Corners.Clear();
        Corners.Add(PlaceAt(points.IsEmpty ? start : points[0].pos));
        int last = 0;
        for (int i = 2; i < points.Length; i++)
        {
            if (!IsStraight(points[last..(i + 1)]))
            {
                last = i - 1;
                Corners.Add(PlaceAt(points[last].pos));
            }
        }
        if (points.Length > 1)
        {
            Corners.Add(PlaceAt(points[^1].pos));
        }
    }

    private static bool IsStraight(ReadOnlySpan<DtStraightPath> points)
    {
        Vector3 start = Of(points[0].pos);
        Vector3 end = Of(points[^1].pos);
        float length = Horizontal(points[0].pos, points[^1].pos);
        if (length <= CloseEnough)
        {
            return true;
        }
        Line line = new(points[0].pos, points[^1].pos, length);
        foreach (DtStraightPath point in points[1..^1])
        {
            float along = line.Along(point.pos);
            if (Horizontal(line.At(along), point.pos) > CloseEnough)
            {
                return false;
            }
            // Where a path runs along the edge of a polygon, Detour can put a crossing before the start of the line or
            // past its end. It is left out: ground that led back above itself would leave no headroom at the turn.
            if (along >= 0 && along <= length
                && Math.Abs(float.Lerp(start.Y, end.Y, along / length) - point.pos.Y) > MaxHeightError)
            {
                return false;
            }
        }
        return true;
    }

    public float GetLength()
    {
        float length = 0;
        for (int i = 1; i < Corners.Count; i++)
        {
            length += Vector3.Distance(Corners[i - 1].Position, Corners[i].Position);
        }
        return length;
    }

    // Ends the way where it first comes within range, and returns its length.
    public float TrimToRange(RcVec3f center, float range)
    {
        Vector3 goal = Of(center);
        if (range > 0 && Vector3.Distance(Corners[0].Position, goal) <= range)
        {
            Corners.RemoveRange(1, Corners.Count - 1);
            return 0;
        }
        for (int i = 1; i < Corners.Count && range > 0; i++)
        {
            Vector3 start = Corners[i - 1].Position;
            Vector3 way = Corners[i].Position - start;
            if (TryEnterRange(start, way, goal, range, out float share))
            {
                Corners[i] = Corners[i] with { Position = start + (way * share) };
                Corners.RemoveRange(i + 1, Corners.Count - i - 1);
                break;
            }
        }
        return GetLength();
    }

    private static bool TryEnterRange(Vector3 start, Vector3 way, Vector3 goal, float range, out float share)
    {
        Vector3 from = start - goal;
        float a = way.LengthSquared();
        float b = Vector3.Dot(from, way);
        float c = from.LengthSquared() - (range * range);
        float root = (b * b) - (a * c);
        share = a > 0 && root >= 0 ? (-b - MathF.Sqrt(root)) / a : -1;
        return share is >= 0 and <= 1;
    }

    public void CopyTo(List<NavigationPlace> corners)
    {
        corners.Clear();
        corners.AddRange(Corners);
    }
}
