// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using DotRecast.Core.Numerics;
using DotRecast.Detour;

namespace Ore.Navigation.DotRecast;

/// <summary>Collects the sides of polygons near a point. One between two polygons of a tile is taken once.</summary>
internal readonly struct GroundLines(Ground ground, Vector3 middle, float radius, List<GroundLine> found) : IDtPolyQuery
{
    public void Process(DtMeshTile tile, ReadOnlySpan<int> polys, ReadOnlySpan<long> polyRefs, int count)
    {
        for (int index = 0; index < count; index++)
        {
            DtPoly polygon = tile.data.polys[polys[index]];
            bool isClosed = ground.IsClosed(tile, polygon);
            for (int side = 0; side < polygon.vertCount; side++)
            {
                int neighbour = polygon.neis[side];
                bool isInTile = neighbour != 0 && (neighbour & DtDetour.DT_EXT_LINK) == 0;
                if (isInTile && IsLeftToNeighbour(tile, polys[index], neighbour - 1, isClosed))
                {
                    continue;
                }
                GroundEdge edge = new(CornerOf(tile, polygon, side), CornerOf(tile, polygon, (side + 1) % polygon.vertCount));
                if (DotRecastNavigator.HorizontalDistance(middle, edge) <= radius)
                {
                    found.Add(new(edge.Start, edge.End, isClosed ? GroundLineKind.Closed : isInTile || HasLink(tile, polygon, side) ? GroundLineKind.Within : GroundLineKind.Border));
                }
            }
        }
    }

    // Between open and closed ground it is the side of the closed one.
    private bool IsLeftToNeighbour(DtMeshTile tile, int own, int other, bool isClosed)
    {
        bool isOtherClosed = ground.IsClosed(tile, tile.data.polys[other]);
        return isClosed == isOtherClosed ? other < own : isOtherClosed;
    }

    // Towards another tile a side is linked only where that has ground too.
    private static bool HasLink(DtMeshTile tile, DtPoly polygon, int side)
    {
        for (int link = polygon.firstLink; link != DtDetour.DT_NULL_LINK; link = tile.links[link].next)
        {
            if (tile.links[link].edge == side)
            {
                return true;
            }
        }
        return false;
    }

    private static Vector3 CornerOf(DtMeshTile tile, DtPoly polygon, int corner)
    {
        int at = polygon.verts[corner] * 3;
        return new(tile.data.verts[at], tile.data.verts[at + 1], tile.data.verts[at + 2]);
    }
}
