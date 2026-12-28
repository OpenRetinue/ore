// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

// UpdateSlicedFindPath is an altered version of the method of that name in DotRecast 2026.3.1, under its licence:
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
using DotRecast.Core.Numerics;
using DotRecast.Detour;
using static Ore.Navigation.DotRecast.RcVectors;

namespace Ore.Navigation.DotRecast;

/// <summary>A query that keeps the open nodes of a path search in a heap. DotRecast 2026.3.1 keeps them in a sorted list, which takes nine tenths of
/// a long search. It takes the nodes in the same order, so it finds the same paths. It also counts what terrain costs.</summary>
/// <remarks>It goes once DotRecast releases a heap of its own. A search has no options, such as the one for any angle.</remarks>
internal sealed class HeapQuery(DtNavMesh mesh, Ground ground) : DtNavMeshQuery(mesh)
{
    // The estimate that Detour adds stays a little below the distance, and so below the cost, since no ground costs less than its length.
    private const float DistanceScale = DtDefaultQueryHeuristic.H_SCALE;

    // A node that has become cheaper is in it twice, and the dearer entry is passed over.
    private readonly PriorityQueue<DtNode, ulong> _open = new();

    public override DtStatus UpdateSlicedFindPath(int maxIter, out int doneIters)
    {
        doneIters = 0;
        if (!m_query.status.InProgress())
        {
            return m_query.status;
        }
        if (!m_openList.IsEmpty())
        {
            // The search has just begun, and this is its start.
            _open.Clear();
            Push(m_openList.Pop());
        }
        if (!m_nav.IsValidPolyRef(m_query.startRef) || !m_nav.IsValidPolyRef(m_query.endRef))
        {
            return Fail();
        }
        while (doneIters < maxIter && TryPop(out DtNode best))
        {
            doneIters++;
            best.flags = (best.flags & ~DtNodeFlags.DT_NODE_OPEN) | DtNodeFlags.DT_NODE_CLOSED;
            if (best.id == m_query.endRef)
            {
                m_query.lastBestNode = best;
                return End();
            }
            DtNode? parent = m_nodePool.GetNodeAtIdx(best.pidx);
            long parentPolygon = parent?.id ?? 0;
            if (m_nav.GetTileAndPolyByRef(best.id, out DtMeshTile tile, out DtPoly polygon).Failed()
                || (parent is not null && !m_nav.IsValidPolyRef(parentPolygon)))
            {
                return Fail();
            }
            float price = ground.CostOf(tile, polygon);
            for (int link = polygon.firstLink; link != DtDetour.DT_NULL_LINK; link = tile.links[link].next)
            {
                long next = tile.links[link].refs;
                if (next != 0 && next != parentPolygon)
                {
                    Visit(best, tile, polygon, price, next);
                }
            }
        }
        return HasOpen() ? m_query.status : End();
    }

    private void Visit(DtNode from, DtMeshTile fromTile, DtPoly fromPolygon, float price, long next)
    {
        m_nav.GetTileAndPolyByRefUnsafe(next, out DtMeshTile tile, out DtPoly polygon);
        if (!m_query.filter.PassFilter(next, tile, polygon))
        {
            return;
        }
        DtNode node = m_nodePool.GetNode(next, 0);
        if (node.pidx != 0 && node.pidx == from.pidx)
        {
            return;
        }
        if (node.flags == 0)
        {
            GetEdgeMidPoint(from.id, fromPolygon, fromTile, next, polygon, tile, ref node.pos);
        }
        // The way from the last edge to the next lies in the polygon before.
        float cost = from.cost + (RcVec3f.Distance(from.pos, node.pos) * price);
        float left = 0;
        if (next == m_query.endRef)
        {
            cost += RcVec3f.Distance(node.pos, m_query.endPos) * ground.CostOf(tile, polygon);
        }
        else
        {
            left = RcVec3f.Distance(node.pos, m_query.endPos) * DistanceScale;
        }
        float total = cost + left;
        if (node.flags != 0 && total >= node.total)
        {
            return;
        }
        node.pidx = m_nodePool.GetNodeIdx(from);
        node.cost = cost;
        node.total = total;
        node.flags = DtNodeFlags.DT_NODE_OPEN;
        Push(node);
        if (left < m_query.lastBestNodeCost)
        {
            m_query.lastBestNodeCost = left;
            m_query.lastBestNode = node;
        }
    }

    /// <summary>The polygon that costs least of those that a place is on or next to: the one under it, and its neighbours whose shared edge is
    /// within a distance. Of those that cost the same the one under it comes first.</summary>
    public long FindCheapest(long under, Vector3 place, float within, GroundFilter filter)
    {
        m_nav.GetTileAndPolyByRefUnsafe(under, out DtMeshTile tile, out DtPoly polygon);
        long cheapest = under;
        float least = ground.CostOf(tile, polygon);
        for (int link = least > 1 ? polygon.firstLink : DtDetour.DT_NULL_LINK; link != DtDetour.DT_NULL_LINK; link = tile.links[link].next)
        {
            long next = tile.links[link].refs;
            m_nav.GetTileAndPolyByRefUnsafe(next, out DtMeshTile nextTile, out DtPoly nextPolygon);
            // Ground that is not there yet has no price.
            if (!filter.Allows(nextTile, nextPolygon))
            {
                continue;
            }
            float cost = ground.CostOf(nextTile, nextPolygon);
            if (cost >= least)
            {
                continue;
            }
            GetPortalPoints(under, polygon, tile, next, nextPolygon, nextTile, out RcVec3f left, out RcVec3f right);
            if (DotRecastNavigator.HorizontalDistance(place, new(new(left.X, left.Y, left.Z), new(right.X, right.Y, right.Z))) <= within)
            {
                (cheapest, least) = (next, cost);
            }
        }
        return cheapest;
    }

    /// <summary>The middle of the edge that two neighbouring polygons share, and what a metre on the second one costs.</summary>
    public RcVec3f GetCrossing(long from, long to, out float priceOfSecond)
    {
        m_nav.GetTileAndPolyByRefUnsafe(from, out DtMeshTile tile, out DtPoly polygon);
        m_nav.GetTileAndPolyByRefUnsafe(to, out DtMeshTile nextTile, out DtPoly nextPolygon);
        priceOfSecond = ground.CostOf(nextTile, nextPolygon);
        RcVec3f middle = default;
        GetEdgeMidPoint(from, polygon, tile, to, nextPolygon, nextTile, ref middle);
        return middle;
    }

    /// <summary>The mean of the corners of a polygon.</summary>
    public RcVec3f GetMiddle(long of)
    {
        m_nav.GetTileAndPolyByRefUnsafe(of, out DtMeshTile tile, out DtPoly polygon);
        Vector3 sum = Vector3.Zero;
        for (int corner = 0; corner < polygon.vertCount; corner++)
        {
            int at = polygon.verts[corner] * 3;
            sum += new Vector3(tile.data.verts[at], tile.data.verts[at + 1], tile.data.verts[at + 2]);
        }
        return Of(sum / polygon.vertCount);
    }

    // By the total, which is not negative, and then by the order in which the nodes came, as DotRecast sorts them.
    private void Push(DtNode node) => _open.Enqueue(node, ((ulong)BitConverter.SingleToUInt32Bits(node.total) << 32) | (uint)node.ptr);

    private bool TryPop(out DtNode node)
    {
        node = HasOpen() ? _open.Dequeue() : null!;
        return node is not null;
    }

    // Afterwards the first entry is one that still counts.
    private bool HasOpen()
    {
        while (_open.TryPeek(out DtNode? node, out ulong order))
        {
            if ((node.flags & DtNodeFlags.DT_NODE_OPEN) != 0 && (uint)(order >> 32) == BitConverter.SingleToUInt32Bits(node.total))
            {
                return true;
            }
            _open.Dequeue();
        }
        return false;
    }

    private DtStatus End() => m_query.status = DtStatus.DT_SUCCESS | (m_query.status & DtStatus.DT_STATUS_DETAIL_MASK);

    private DtStatus Fail() => m_query.status = DtStatus.DT_FAILURE;
}
