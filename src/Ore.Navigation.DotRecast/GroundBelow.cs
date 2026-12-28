// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using DotRecast.Core.Numerics;
using DotRecast.Detour;

namespace Ore.Navigation.DotRecast;

/// <summary>Finds the highest point of the ground exactly under or above another, between two heights.</summary>
internal struct GroundBelow(DtNavMeshQuery query, RcVec3f center, float lowest, float highest) : IDtPolyQuery
{
    public RcVec3f? Point { get; private set; }

    public void Process(DtMeshTile tile, ReadOnlySpan<int> polys, ReadOnlySpan<long> polyRefs, int count)
    {
        for (int i = 0; i < count; i++)
        {
            query.ClosestPointOnPoly(polyRefs[i], center, out RcVec3f point, out bool isOver);
            if (isOver && point.Y >= lowest && point.Y <= highest && !(Point is { } found && found.Y >= point.Y))
            {
                Point = point;
            }
        }
    }
}
