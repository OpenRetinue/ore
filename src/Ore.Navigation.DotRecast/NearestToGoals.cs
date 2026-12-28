// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using DotRecast.Core.Numerics;
using DotRecast.Detour;

namespace Ore.Navigation.DotRecast;

/// <summary>A goal, and the ground nearest to it as far as was looked.</summary>
/// <param name="Position">The goal.</param>
/// <param name="Near">The goal, or a point on the way to it that lies near enough for Detour to work with.</param>
internal record struct NearGoal(Vector3 Position, RcVec3f Near)
{
    public float DistanceSquared { get; set; } = float.PositiveInfinity;

    public long Polygon { get; set; }

    public RcVec3f Point { get; set; }
}

/// <summary>Finds the ground nearest to each of several goals.</summary>
internal struct NearestToGoals(DtNavMeshQuery query, List<NearGoal> goals) : IDtPolyQuery
{
    private float _distanceSquared = float.PositiveInfinity;

    /// <summary>How far the nearest ground is from the goal that has it.</summary>
    public readonly float Distance => MathF.Sqrt(_distanceSquared);

    public void Process(DtMeshTile tile, ReadOnlySpan<int> polys, ReadOnlySpan<long> polyRefs, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Consider(polyRefs[i]);
        }
    }

    public void Consider(long polygon)
    {
        foreach (ref NearGoal goal in CollectionsMarshal.AsSpan(goals))
        {
            query.ClosestPointOnPoly(polygon, goal.Near, out RcVec3f point, out _);
            float distanceSquared = RcVec3f.DistanceSquared(goal.Near, point);
            if (distanceSquared < goal.DistanceSquared)
            {
                (goal.DistanceSquared, goal.Polygon, goal.Point) = (distanceSquared, polygon, point);
                _distanceSquared = Math.Min(_distanceSquared, distanceSquared);
            }
        }
    }
}
