// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using DotRecast.Core.Numerics;
using DotRecast.Detour;
using static Ore.Navigation.DotRecast.RcVectors;

namespace Ore.Navigation.DotRecast;

/// <summary>Which polygons a question may use. What terrain costs is counted by <see cref="HeapQuery"/>.</summary>
internal sealed class GroundFilter(Ground ground) : IDtQueryFilter
{
    private readonly HashSet<long> _escape = [];
    private readonly List<int> _reachable = [];
    private readonly Stack<long> _open = new();
    private readonly List<(long Polygon, int Label)> _exits = [];
    private GroundLabels? _labels;

    /// <summary>The layers of which a polygon needs one.</summary>
    public uint Layers { get; set; } = uint.MaxValue;

    public bool IncludesClosed { get; set; }

    /// <summary>Whether a walker starts where its paths may not lead, and crosses such ground at first.</summary>
    public bool IsLeaving => _escape.Count > 0;

    /// <summary>Whether the ground that a walker leaves counts. It does not for a path that begins where it is outside.</summary>
    public bool HasLeft { get; set; }

    /// <summary>Whether a walker may be on a polygon, apart from where it can come from.</summary>
    public bool Allows(DtMeshTile tile, DtPoly polygon) =>
        (ground.LayersOf(tile, polygon) & Layers) != 0 && (IncludesClosed || !ground.IsClosed(tile, polygon));

    public bool PassFilter(long refs, DtMeshTile tile, DtPoly poly) =>
        _labels is null
            ? Allows(tile, poly)
            : (!HasLeft && _escape.Contains(refs)) || _reachable.Contains(_labels.Of(tile, poly));

    public float GetCost(
        RcVec3f pa,
        RcVec3f pb,
        long prevRef,
        DtMeshTile prevTile,
        DtPoly prevPoly,
        long curRef,
        DtMeshTile curTile,
        DtPoly curPoly,
        long nextRef,
        DtMeshTile nextTile,
        DtPoly nextPoly) => RcVec3f.Distance(pa, pb);

    /// <summary>
    /// Limits the filter to what can be reached from a polygon. A walker that stands where its paths may not lead, such
    /// as under an object that closed the ground, may cross the ground of that kind around it.
    /// </summary>
    public void ReachFrom(long start, GroundLabels labels)
    {
        _labels = labels;
        _escape.Clear();
        _reachable.Clear();
        _exits.Clear();
        HasLeft = false;
        ground.Mesh.GetTileAndPolyByRefUnsafe(start, out DtMeshTile tile, out DtPoly polygon);
        int label = labels.Of(tile, polygon);
        if (label != 0)
        {
            _reachable.Add(label);
            return;
        }
        Escape(start, ground.IsClosed(tile, polygon));
    }

    /// <summary>Limits it further to what can be reached without crossing an obstacle that the walker does not stand in.</summary>
    public void LeaveAroundObstacles(Vector3 from)
    {
        int kept = 0;
        for (int index = 0; index < _exits.Count; index++)
        {
            if (IsFree(from, _exits[index].Polygon, out _))
            {
                _exits[kept++] = _exits[index];
            }
        }
        _exits.RemoveRange(kept, _exits.Count - kept);
        kept = 0;
        for (int index = 0; index < _reachable.Count; index++)
        {
            if (HasExit(_reachable[index]))
            {
                _reachable[kept++] = _reachable[index];
            }
        }
        _reachable.RemoveRange(kept, _reachable.Count - kept);
    }

    /// <summary>Lists what can be reached from a polygon, unless that is more than so many polygons.</summary>
    /// <returns>Whether it is all of it.</returns>
    public bool TryListReachable(long start, int most, List<long> found)
    {
        found.Clear();
        found.Add(start);
        for (int index = 0; index < found.Count; index++)
        {
            ground.Mesh.GetTileAndPolyByRefUnsafe(found[index], out DtMeshTile tile, out DtPoly polygon);
            for (int link = polygon.firstLink; link != DtDetour.DT_NULL_LINK; link = tile.links[link].next)
            {
                long next = tile.links[link].refs;
                if (next == 0 || found.Contains(next))
                {
                    continue;
                }
                ground.Mesh.GetTileAndPolyByRefUnsafe(next, out DtMeshTile nextTile, out DtPoly nextPolygon);
                if (!PassFilter(next, nextTile, nextPolygon))
                {
                    continue;
                }
                if (found.Count == most)
                {
                    return false;
                }
                found.Add(next);
            }
        }
        return true;
    }

    private bool HasExit(int label)
    {
        for (int index = 0; index < _exits.Count; index++)
        {
            if (_exits[index].Label == label)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>The nearest place outside from which a way leads to a polygon.</summary>
    public bool TryFindExit(Vector3 from, long to, out long polygon, out RcVec3f point)
    {
        ground.Mesh.GetTileAndPolyByRefUnsafe(to, out DtMeshTile tile, out DtPoly goal);
        int label = _labels!.Of(tile, goal);
        polygon = 0;
        point = default;
        float nearest = float.PositiveInfinity;
        foreach ((long exit, int exitLabel) in _exits)
        {
            if (exitLabel == label && IsFree(from, exit, out RcVec3f place) && RcVec3f.DistanceSquared(Of(from), place) is float distance
                && distance < nearest)
            {
                (nearest, polygon, point) = (distance, exit, place);
            }
        }
        return polygon != 0;
    }

    private bool IsFree(Vector3 from, long exit, out RcVec3f point)
    {
        ground.Query.ClosestPointOnPoly(exit, Of(from), out point, out _);
        return ground.ShareBeforeObstacles(from, new(point.X, point.Y, point.Z)) == 1;
    }

    private void Escape(long current, bool isClosed)
    {
        _escape.Add(current);
        _open.Push(current);
        while (_open.TryPop(out current))
        {
            ground.Mesh.GetTileAndPolyByRefUnsafe(current, out DtMeshTile tile, out DtPoly polygon);
            for (int link = polygon.firstLink; link != DtDetour.DT_NULL_LINK; link = tile.links[link].next)
            {
                long next = tile.links[link].refs;
                if (next == 0)
                {
                    continue;
                }
                ground.Mesh.GetTileAndPolyByRefUnsafe(next, out DtMeshTile nextTile, out DtPoly nextPolygon);
                int label = _labels!.Of(nextTile, nextPolygon);
                if (label != 0)
                {
                    _exits.Add((next, label));
                    if (!_reachable.Contains(label))
                    {
                        _reachable.Add(label);
                    }
                }
                else if (ground.IsClosed(nextTile, nextPolygon) == isClosed && ground.LayersOf(nextTile, nextPolygon) != 0 && _escape.Add(next))
                {
                    _open.Push(next);
                }
            }
        }
    }
}
