// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Formations;

/// <summary>
/// Where a leader has walked, so that others can follow it in single file. The trail is a list of points, the oldest
/// first, which the caller keeps.
/// </summary>
public static class LeaderTrail
{
    /// <summary>
    /// Adds where the leader is, once it has moved far enough from the last point. Call it each time the leader moves,
    /// before <see cref="PointBehind"/>.
    /// </summary>
    /// <param name="points">The trail, with room for more points. When it is full, the oldest point is dropped.</param>
    /// <param name="count">How many points the trail has.</param>
    /// <param name="leader">Where the leader is.</param>
    /// <param name="spacingMeters">How far it moves before the next point is added.</param>
    /// <param name="jumpMeters">
    /// A leader that is further than this from the last point did not walk there, and the trail starts afresh. It has
    /// to be more than the spacing and the longest move between two calls together.
    /// </param>
    /// <returns>How many points the trail has now.</returns>
    public static int Record(
        Span<Vector3> points, int count, Vector3 leader, float spacingMeters, float jumpMeters)
    {
        ArgumentOutOfRangeException.ThrowIfZero(points.Length, nameof(points));
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, points.Length);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(spacingMeters);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(jumpMeters, spacingMeters);
        float moved = count == 0 ? 0 : Vector3.Distance(points[count - 1], leader);
        if (!float.IsFinite(moved + leader.LengthSquared()))
        {
            throw new ArgumentException($"The leader is not at a finite point: {leader}.", nameof(leader));
        }
        if (count > 0 && moved < spacingMeters)
        {
            return count;
        }
        if (moved > jumpMeters)
        {
            count = 0;
        }
        if (count == points.Length)
        {
            points[1..].CopyTo(points);
            count--;
        }
        points[count] = leader;
        return count + 1;
    }

    /// <summary>
    /// The point at a distance behind the place where the leader will stop, measured back along the path it has left
    /// and then along its trail. A trail that is too short gives its oldest point.
    /// </summary>
    /// <param name="trail">The points of the trail, the oldest first.</param>
    /// <param name="leader">Where the leader is.</param>
    /// <param name="path">The corners that the leader has yet to reach, or nothing when it stands.</param>
    /// <param name="distanceMeters">How far behind.</param>
    /// <param name="missingMeters">How much of the distance the trail is too short for, or 0. Followers for whom
    /// something is missing all get the same point.</param>
    public static Vector3 PointBehind(
        ReadOnlySpan<Vector3> trail,
        Vector3 leader,
        ReadOnlySpan<Vector3> path,
        float distanceMeters,
        out float missingMeters)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(distanceMeters);
        Vector3 point = path.IsEmpty ? leader : path[^1];
        float left = distanceMeters;
        for (int corner = path.Length - 2; corner >= 0; corner--)
        {
            WalkBack(ref point, path[corner], ref left);
        }
        WalkBack(ref point, leader, ref left);
        for (int index = trail.Length - 1; index >= 0 && left > 0; index--)
        {
            WalkBack(ref point, trail[index], ref left);
        }
        missingMeters = left;
        return point;
    }

    private static void WalkBack(ref Vector3 point, Vector3 to, ref float left)
    {
        float length = Vector3.Distance(point, to);
        point = length > left ? Vector3.Lerp(point, to, left / length) : to;
        left = Math.Max(0, left - length);
    }
}
