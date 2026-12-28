// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using DotRecast.Core.Numerics;
using DotRecast.Detour;

namespace Ore.Navigation.DotRecast;

/// <summary>
/// Finds the point of the ground nearest to another. Detour's own search prefers no floor among those within a step's
/// height, and floors can lie closer together than the mesh is exact.
/// </summary>
/// <param name="query">Where to look.</param>
/// <param name="center">The other point.</param>
/// <param name="straightReach">
/// Ground that is no farther than this exactly under or above the point goes before any beside it. On a slope, the
/// nearest point is beside one that is not quite on the mesh.
/// </param>
/// <param name="mostAbove">How far above the point ground may be to count.</param>
internal struct NearestGround(DtNavMeshQuery query, RcVec3f center, float straightReach, float mostAbove = float.PositiveInfinity) : IDtPolyQuery
{
    private const float Aside = 0.01f;

    private bool _isStraight;
    private float _distanceSquared = float.PositiveInfinity;

    public long Polygon { get; private set; }

    public RcVec3f Point { get; private set; }

    public readonly float Distance => MathF.Sqrt(_distanceSquared);

    public void Process(DtMeshTile tile, ReadOnlySpan<int> polys, ReadOnlySpan<long> polyRefs, int count)
    {
        for (int i = 0; i < count; i++)
        {
            query.ClosestPointOnPoly(polyRefs[i], center, out RcVec3f point, out _);
            if (point.Y - center.Y > mostAbove)
            {
                continue;
            }
            float distanceSquared = RcVec3f.DistanceSquared(center, point);
            bool isStraight = Math.Abs(point.Y - center.Y) <= straightReach
                && Math.Abs(point.X - center.X) <= Aside
                && Math.Abs(point.Z - center.Z) <= Aside;
            if (isStraight == _isStraight ? distanceSquared < _distanceSquared : isStraight)
            {
                _isStraight = isStraight;
                _distanceSquared = distanceSquared;
                Polygon = polyRefs[i];
                Point = point;
            }
        }
    }
}
