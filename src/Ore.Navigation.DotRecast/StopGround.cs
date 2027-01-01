// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using DotRecast.Detour;

namespace Ore.Navigation.DotRecast;

/// <summary>Adds the ground of a <see cref="NavigationStop"/> to a build, and finds the stops that join no other ground when they are open.</summary>
internal static class StopGround
{
    // Far enough to join ground that is close to the deck, also where neither follows the cells of the mesh.
    private const float RimMeters = 0.3f;

    // How far from the deck the ground beside it may begin.
    public const float GapMeters = 0.1f;

    private const float HeightAbove = 2;
    private const float DepthBelow = 0.1f;

    // The ground that closes with a stop, with room for the cells of the mesh.
    private const float MetersAround = 0.75f;

    public static string[] FindUnjoined(IEnumerable<NavigationMesh> pieces, IEnumerable<KeyValuePair<ulong, NavigationStop>> stops)
    {
        NavigationMesh[] all = [.. pieces];
        KeyValuePair<ulong, NavigationStop>[] toJoin = [.. stops.Where(stop => stop.Value.Joins && Array.Exists(all, piece => piece.Geometry.StopKeys.Contains(stop.Key)))
            .OrderBy(static stop => stop.Value.Name, StringComparer.Ordinal)];
        if (toJoin.Length == 0)
        {
            return [];
        }
        var ground = Ground.ForOnly(all);
        foreach (NavigationMesh piece in all)
        {
            ground.Add(piece);
        }
        return [.. toJoin.Where(stop => !IsJoined(ground, stop.Key, stop.Value)).Select(static stop => stop.Value.Name)];
    }

    /// <summary>What closes while nothing stands there: as around a hole, also the ground beside it up to a walker's radius from its edge.</summary>
    public static NavigationObstacle ObstacleOf(NavigationStop stop)
    {
        (Vector3 low, Vector3 high) = BoundsOf(stop);
        Vector3 middle = (low + high) / 2;
        (float floor, float top) = stop.HasRim ? (0, 0) : (low.Y, high.Y);
        return new(
            ToWorld(stop, new(middle.X, (floor + top + HeightAbove - DepthBelow) / 2, middle.Z)),
            new(high.X - low.X + (2 * GapMeters), top - floor + HeightAbove + DepthBelow, high.Z - low.Z + (2 * GapMeters)),
            stop.YawRadians);
    }

    /// <summary>The lowest and the highest height of the floor of a stop, from what <see cref="ObstacleOf"/> gives.</summary>
    public static (float Lowest, float Highest) HeightsOfFloor(in NavigationObstacle closed) =>
        (closed.Center.Y - (closed.Size.Y / 2) + DepthBelow, closed.Center.Y + (closed.Size.Y / 2) - HeightAbove);

    public static void Add(NavigationStop stop, float maxClimb, List<Vector3> vertices, List<int> triangles)
    {
        int first = vertices.Count;
        vertices.AddRange(stop.Vertices.Select(vertex => ToWorld(stop, vertex)));
        triangles.AddRange(stop.Triangles.Select(corner => corner + first));
        if (!stop.HasRim)
        {
            return;
        }
        foreach (Vector3[] triangle in FindTrianglesAtEdge(stop, maxClimb))
        {
            first = vertices.Count;
            List<Vector2> outline = OutlineOf(triangle, RimMeters);
            vertices.AddRange(outline.Select(corner => ToWorld(stop, new(corner.X, 0, corner.Y))));
            for (int corner = 2; corner < outline.Count; corner++)
            {
                triangles.AddRange([first, first + corner - 1, first + corner]);
            }
        }
    }

    // Each gets a rim of its own, so that holes and notches of the deck stay. Where the triangles of a deck do not share their corners there are more of them than needed, which does no harm.
    private static IEnumerable<Vector3[]> FindTrianglesAtEdge(NavigationStop stop, float maxClimb)
    {
        Vector3[][] all = [.. stop.Triangles.Chunk(3).Select(corners => Array.ConvertAll(corners, corner => stop.Vertices[corner]))
            .Where(triangle => Vector3.Cross(triangle[1] - triangle[0], triangle[2] - triangle[0]).Y > 0 && triangle.Min(static corner => corner.Y) <= maxClimb)];
        HashSet<(Vector3 From, Vector3 To)> sides = [.. all.SelectMany(static triangle => SidesOf(triangle))];
        return all.Where(triangle => SidesOf(triangle).Any(side => !sides.Contains((side.To, side.From))));

        static IEnumerable<(Vector3 From, Vector3 To)> SidesOf(Vector3[] triangle) => Enumerable.Range(0, 3).Select(corner => (triangle[corner], triangle[(corner + 1) % 3]));
    }

    public static void ThrowIfInvalid(NavigationStop stop)
    {
        if (string.IsNullOrEmpty(stop.Name) || stop.Triangles.Count == 0 || stop.Triangles.Count % 3 != 0
            || stop.Triangles.Any(corner => corner < 0 || corner >= stop.Vertices.Count))
        {
            throw new ArgumentException($"The stop '{stop.Name}' needs a name and triangles, each with three corners that exist.");
        }
        if (!stop.Vertices.Append(stop.Position).All(static vertex => Vector3.AllWhereAllBitsSet(Vector3.IsFinite(vertex))) || !float.IsFinite(stop.YawRadians))
        {
            throw new ArgumentException($"The stop '{stop.Name}' is not made of finite numbers.");
        }
    }

    /// <summary>The outline of a triangle with a rim around it, in the order of the ground's triangles, by Andrew's monotone chain.</summary>
    public static List<Vector2> OutlineOf(Vector3[] triangle, float rimMeters)
    {
        Vector2[] points = [.. triangle
            .SelectMany(vertex => new Vector2[] { new(-1, -1), new(-1, 1), new(1, 1), new(1, -1) }.Select(corner => new Vector2(vertex.X, vertex.Z) + (corner * rimMeters)))
            .Distinct().OrderBy(static point => point.X).ThenBy(static point => point.Y)];
        List<Vector2> outline = [];
        foreach (Vector2[] side in new[] { points, [.. points.Reverse()] })
        {
            int before = outline.Count;
            foreach (Vector2 point in side)
            {
                while (outline.Count >= before + 2 && Turn(outline[^2], outline[^1], point) >= 0)
                {
                    outline.RemoveAt(outline.Count - 1);
                }
                outline.Add(point);
            }
            outline.RemoveAt(outline.Count - 1);
        }
        return outline;

        static float Turn(Vector2 from, Vector2 over, Vector2 to) => ((over.X - from.X) * (to.Y - from.Y)) - ((over.Y - from.Y) * (to.X - from.X));
    }

    private static (Vector3 Low, Vector3 High) BoundsOf(NavigationStop stop) => (stop.Vertices.Aggregate(Vector3.Min), stop.Vertices.Aggregate(Vector3.Max));

    // The middle can lie in a hole, and on uneven ground no height is right everywhere, so it is the first middle of a triangle with ground, from the middle of the deck outwards.
    private static long FindPolygonNearMiddle(Ground ground, GroundFilter filter, NavigationStop stop)
    {
        (Vector3 low, Vector3 high) = BoundsOf(stop);
        Vector3 middle = (low + high) / 2;
        return stop.Triangles.Chunk(3).Select(corners => (stop.Vertices[corners[0]] + stop.Vertices[corners[1]] + stop.Vertices[corners[2]]) / 3)
            .OrderBy(floor => Vector2.DistanceSquared(new(floor.X, floor.Z), new(middle.X, middle.Z)))
            .Select(floor => ToWorld(stop, floor))
            .Select(floor => ground.FindNearest(new(floor.X, floor.Y, floor.Z), RimMeters, RimMeters, filter, RimMeters).Polygon)
            .FirstOrDefault(static polygon => polygon != 0);
    }

    public static Vector3 ToWorld(NavigationStop stop, Vector3 point) =>
        stop.Position + Vector3.Transform(point, Quaternion.CreateFromAxisAngle(Vector3.UnitY, stop.YawRadians));

    // Whether a point of the world lies on the deck or above it, or no farther from it than some metres.
    private static bool IsOn(NavigationStop stop, Vector3 point, float metersAround)
    {
        Vector3 own = Vector3.Transform(point - stop.Position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -stop.YawRadians));
        (Vector3 low, Vector3 high) = BoundsOf(stop);
        return own.X >= low.X - metersAround && own.X <= high.X + metersAround && own.Z >= low.Z - metersAround && own.Z <= high.Z + metersAround
            && own.Y >= low.Y - RimMeters && own.Y <= high.Y + RimMeters;
    }

    private static bool IsJoined(Ground ground, ulong key, NavigationStop stop)
    {
        ground.SetClosed(key, false);
        ground.Update();
        GroundFilter filter = new(ground) { Layers = uint.MaxValue };
        // One polygon can cover the deck and much of the landing, so its own middle says nothing.
        long first = FindPolygonNearMiddle(ground, filter, stop);
        HashSet<long> seen = [first];
        Stack<long> open = new();
        if (first != 0)
        {
            open.Push(first);
        }
        bool isJoined = false;
        while (!isJoined && open.TryPop(out long current))
        {
            ground.Mesh.GetTileAndPolyByRefUnsafe(current, out DtMeshTile tile, out DtPoly polygon);
            for (int link = polygon.firstLink; link != DtDetour.DT_NULL_LINK; link = tile.links[link].next)
            {
                long next = tile.links[link].refs;
                if (next == 0 || !seen.Add(next))
                {
                    continue;
                }
                ground.Mesh.GetTileAndPolyByRefUnsafe(next, out DtMeshTile nextTile, out DtPoly nextPolygon);
                if (filter.Allows(nextTile, nextPolygon))
                {
                    isJoined |= !IsOn(stop, MiddleOf(nextTile, nextPolygon), MetersAround);
                    open.Push(next);
                }
            }
        }
        ground.SetClosed(key, true);
        return isJoined;
    }

    private static Vector3 MiddleOf(DtMeshTile tile, DtPoly polygon)
    {
        Vector3 sum = Vector3.Zero;
        for (int corner = 0; corner < polygon.vertCount; corner++)
        {
            int vertex = polygon.verts[corner] * 3;
            sum += new Vector3(tile.data.verts[vertex], tile.data.verts[vertex + 1], tile.data.verts[vertex + 2]);
        }
        return sum / polygon.vertCount;
    }
}
