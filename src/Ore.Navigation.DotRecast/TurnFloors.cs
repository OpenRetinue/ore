// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation.DotRecast;

/// <summary>The floor of a stop that lies where that of another does, such as a floor that is whole and then broken.</summary>
/// <param name="Triangles">Its triangles in the geometry.</param>
/// <param name="With">The keys of the stops with which it takes turns.</param>
internal sealed record TurnFloor(int[] Triangles, ulong[] With);

/// <summary>Finds which stops take turns at one place. The ground there is marked by whose it is, so that one that is away leaves that of the other open.</summary>
internal static class TurnFloors
{
    // Stops side by side touch each other, and are to close each other's edge.
    private const float LeastOverlapMeters = 0.5f;

    public static NavigationGeometry WithTurns(NavigationGeometry geometry, NavigationMeshSettings settings, GroundRegions? regions = null)
    {
        ulong[] keys = [.. geometry.Turns.Keys.Order()];
        Dictionary<ulong, TurnFloor> found = [];
        foreach (ulong key in keys)
        {
            ulong[] with = [.. keys.Where(other => other != key && regions?.AreAllApart(key, other) != true && TakeTurns(geometry.PreparedObstacles[key], geometry.PreparedObstacles[other], settings))];
            if (with.Length > 0)
            {
                found.Add(key, geometry.Turns[key] with { With = with });
            }
        }
        return geometry with { Turns = found };
    }

    private static bool TakeTurns(in NavigationObstacle one, in NavigationObstacle other, NavigationMeshSettings settings) =>
        (Closes(one, other, settings) || Closes(other, one, settings)) && Overlap(one, other) && Overlap(other, one);

    private static bool Closes(in NavigationObstacle one, in NavigationObstacle other, NavigationMeshSettings settings)
    {
        (float lowest, float highest) = TileBuilder.HeightsClosedBy(settings, one);
        (float low, float high) = StopGround.HeightsOfFloor(other);
        return low <= highest && high >= lowest;
    }

    // Whether no side of the first box parts them, as seen from above.
    private static bool Overlap(in NavigationObstacle one, in NavigationObstacle other)
    {
        (Vector2 right, Vector2 ahead, Vector2 half) = SidesOf(one);
        (Vector2 otherRight, Vector2 otherAhead, Vector2 otherHalf) = SidesOf(other);
        Vector2 between = new(other.Center.X - one.Center.X, other.Center.Z - one.Center.Z);
        return Reaches(right, half.X) && Reaches(ahead, half.Y);

        bool Reaches(Vector2 axis, float own) =>
            own + (otherHalf.X * Math.Abs(Vector2.Dot(otherRight, axis))) + (otherHalf.Y * Math.Abs(Vector2.Dot(otherAhead, axis))) - Math.Abs(Vector2.Dot(between, axis))
                >= LeastOverlapMeters;
    }

    private static (Vector2 Right, Vector2 Ahead, Vector2 Half) SidesOf(in NavigationObstacle box)
    {
        var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, box.YawRadians);
        Vector3 right = Vector3.Transform(Vector3.UnitX, turned);
        Vector3 ahead = Vector3.Transform(Vector3.UnitZ, turned);
        return (new(right.X, right.Z), new(ahead.X, ahead.Z), new((box.Size.X / 2) - StopGround.GapMeters, (box.Size.Z / 2) - StopGround.GapMeters));
    }
}
