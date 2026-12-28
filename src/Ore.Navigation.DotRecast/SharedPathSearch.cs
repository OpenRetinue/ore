// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using DotRecast.Core.Numerics;
using DotRecast.Detour;

namespace Ore.Navigation.DotRecast;

/// <summary>The cheapest ways to one polygon from all around it, as a tree in which each polygon knows the next one.</summary>
internal sealed class SharedPathSearch(DotRecastNavigator navigator, Ground ground) : ISharedPathSearch
{
    private readonly DotRecastNavigator _navigator = navigator;
    private readonly Ground _ground = ground;
    private readonly GroundFilter _filter = new(ground);
    private readonly Dictionary<long, int> _indices = [];
    private readonly PriorityQueue<int, ulong> _open = new();
    private Node[] _nodes = new Node[256];
    private int _count;
    private int _agentType;
    private (long Revision, long Additions, long Costs) _begunOn;
    private bool _isInUse;

    // A polygon, the next one on its way, what the way costs, and where it leaves the polygon.
    private record struct Node(long Polygon, int Next, float Cost, RcVec3f Exit, bool IsKnown);

    public long Goal { get; private set; }

    public long Nodes { get; private set; }

    public bool IsCurrent => _begunOn == (_ground.Revision, _ground.Additions, _ground.CostChanges);

    public void Begin(int agentType, uint layers, long goal)
    {
        (_agentType, _filter.Layers, Goal, Nodes, _count, _isInUse) = (agentType, layers, goal, 0, 0, true);
        _begunOn = (_ground.Revision, _ground.Additions, _ground.CostChanges);
        _indices.Clear();
        _open.Clear();
        // From the middle, since those who share it can have places of their own on that ground.
        Offer(goal, -1, 0, _ground.Query.GetMiddle(goal));
    }

    public bool Reach(NavigationPlace start, long mostNodes)
    {
        if (!_navigator.TryStartShared(_agentType, start, Goal, out long polygon))
        {
            return true;
        }
        long before = Nodes;
        while (!Knows(polygon))
        {
            if (Nodes - before >= mostNodes)
            {
                _navigator.CountNodes(Nodes - before);
                return false;
            }
            if (!Expand())
            {
                break;
            }
        }
        _navigator.CountNodes(Nodes - before);
        return true;
    }

    public void GoOnTo(long nodes)
    {
        while (Nodes < nodes && Expand())
        {
        }
    }

    public bool Knows(long polygon) => _indices.TryGetValue(polygon, out int index) && _nodes[index].IsKnown;

    /// <summary>Lists the polygons of the way from a place, whose polygon is known.</summary>
    public int ListPolygons(long from, RcVec3f start, ref long[] polygons)
    {
        int index = _indices[from];
        Node node = _nodes[index];
        int next = node.Next;
        // The way in the tree is that of whoever comes through the polygon. From within it another side can be nearer. Only those whose ways cost less count, which are
        // all known by now, whoever asked before. None of them comes back here.
        _ground.Mesh.GetTileAndPolyByRefUnsafe(from, out DtMeshTile tile, out DtPoly polygon);
        float price = _ground.CostOf(tile, polygon);
        float least = float.PositiveInfinity;
        for (int link = polygon.firstLink; link != DtDetour.DT_NULL_LINK; link = tile.links[link].next)
        {
            if (tile.links[link].refs is var beside and not 0
                && _indices.TryGetValue(beside, out int candidate)
                && _nodes[candidate].Cost < node.Cost)
            {
                RcVec3f crossing = _ground.Query.GetCrossing(from, beside, out float priceBeside);
                float cost = (RcVec3f.Distance(start, crossing) * price) + (RcVec3f.Distance(crossing, _nodes[candidate].Exit) * priceBeside) + _nodes[candidate].Cost;
                if (cost < least)
                {
                    (least, next) = (cost, candidate);
                }
            }
        }
        polygons[0] = from;
        int count = 1;
        for (; next >= 0; next = _nodes[next].Next)
        {
            if (count == polygons.Length)
            {
                Array.Resize(ref polygons, count * 2);
            }
            polygons[count++] = _nodes[next].Polygon;
        }
        return count;
    }

    public void Dispose()
    {
        if (_isInUse)
        {
            _isInUse = false;
            _navigator.TakeBack(this);
        }
    }

    private bool Expand()
    {
        while (_open.TryDequeue(out int index, out ulong order))
        {
            Node node = _nodes[index];
            // One that has become cheaper is in it twice.
            if (node.IsKnown || (uint)(order >> 32) != BitConverter.SingleToUInt32Bits(node.Cost))
            {
                continue;
            }
            _nodes[index].IsKnown = true;
            Nodes++;
            _ground.Mesh.GetTileAndPolyByRefUnsafe(node.Polygon, out DtMeshTile tile, out DtPoly polygon);
            float price = _ground.CostOf(tile, polygon);
            for (int link = polygon.firstLink; link != DtDetour.DT_NULL_LINK; link = tile.links[link].next)
            {
                long beside = tile.links[link].refs;
                if (beside == 0 || Knows(beside))
                {
                    continue;
                }
                _ground.Mesh.GetTileAndPolyByRefUnsafe(beside, out DtMeshTile besideTile, out DtPoly besidePolygon);
                if (_filter.Allows(besideTile, besidePolygon))
                {
                    RcVec3f crossing = _ground.Query.GetCrossing(node.Polygon, beside, out _);
                    Offer(beside, index, node.Cost + (RcVec3f.Distance(node.Exit, crossing) * price), crossing);
                }
            }
            return true;
        }
        return false;
    }

    private void Offer(long polygon, int next, float cost, RcVec3f exit)
    {
        ref int index = ref CollectionsMarshal.GetValueRefOrAddDefault(_indices, polygon, out bool isListed);
        if (!isListed)
        {
            index = _count++;
            if (index == _nodes.Length)
            {
                Array.Resize(ref _nodes, index * 2);
            }
        }
        else if (_nodes[index].Cost <= cost)
        {
            return;
        }
        _nodes[index] = new(polygon, next, cost, exit, IsKnown: false);
        _open.Enqueue(index, ((ulong)BitConverter.SingleToUInt32Bits(cost) << 32) | (uint)index);
    }
}
