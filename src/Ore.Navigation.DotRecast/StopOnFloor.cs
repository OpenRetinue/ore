// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation.DotRecast;

/// <summary>Finds the stops that need no ground of their own, see <see cref="NavigationStop.GivesWayToFloor"/>.</summary>
internal static class StopOnFloor
{
    // How far the deck may lie above the floor, and how far beside a point of it the floor may be, such as at the edge of the hole that it has left.
    private const float ToleranceMeters = 0.1f;
    private const float Rounding = 1e-3f;

    private static readonly Vector2[] Around = [new(0, 0), new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(-1, -1), new(1, -1), new(-1, 1)];

    /// <summary>Whether the whole deck lies on or under the floor of the geometry, so that nobody ever walks on ground of its own.</summary>
    public static bool IsOnFloor(NavigationStop stop, NavigationGeometry geometry, NavigationMeshSettings settings)
    {
        Vector3[] deck = [.. stop.Vertices.Select(vertex => StopGround.ToWorld(stop, vertex))];
        Vector3 margin = new(ToleranceMeters);
        Vector3 low = deck.Aggregate(Vector3.Min) - margin;
        Vector3 high = deck.Aggregate(Vector3.Max) + margin;
        Triangle[] surface = [.. TrianglesOf(deck, stop.Triangles)];
        Triangle[] floor = [.. TrianglesOf(geometry.Vertices, geometry.Triangles)
            .Where((triangle, index) => (geometry.TriangleLayers[index] & stop.Layers) == stop.Layers && stop.Layers != 0 && triangle.IsWalkable(settings) && triangle.IsNear(low, high))];
        // Ground under anything lower than a walker is not in the mesh.
        float lowest = stop.Position.Y - ToleranceMeters - Rounding;
        float highest = stop.Position.Y + settings.AgentHeight - ToleranceMeters;
        bool isAnyOnFloor = false;
        foreach (Vector2 point in PointsOf(deck, surface, low, high, settings.CellSize))
        {
            if (FindFloor(point) is not { } height)
            {
                return false;
            }
            foreach (Triangle triangle in surface)
            {
                if (!triangle.IsWalkable(settings) || triangle.HeightAt(point) is not { } top)
                {
                    continue;
                }
                float step = top - height;
                if (step <= ToleranceMeters + Rounding)
                {
                    isAnyOnFloor = true;
                }
                else if (step <= settings.MaxClimb + settings.CellHeight)
                {
                    // Somebody can step onto it from the floor, such as onto stairs.
                    return false;
                }
            }
        }
        return isAnyOnFloor;

        float? FindFloor(Vector2 point)
        {
            foreach (Vector2 side in Around)
            {
                if (FloorAt(point + (side * ToleranceMeters)) is { } height)
                {
                    return height;
                }
            }
            return null;
        }

        float? FloorAt(Vector2 point)
        {
            float? found = null;
            foreach (Triangle triangle in floor)
            {
                if (triangle.HeightAt(point) is { } height && height >= lowest && height <= highest && !(found > height))
                {
                    found = height;
                }
            }
            return found;
        }
    }

    private static IEnumerable<Triangle> TrianglesOf(IReadOnlyList<Vector3> vertices, IReadOnlyList<int> corners) =>
        Enumerable.Range(0, corners.Count / 3).Select(index => new Triangle(vertices[corners[index * 3]], vertices[corners[(index * 3) + 1]], vertices[corners[(index * 3) + 2]]));

    // The corners of the deck, and what lies on it of a grid as fine as the cells of the mesh.
    private static IEnumerable<Vector2> PointsOf(Vector3[] deck, Triangle[] surface, Vector3 low, Vector3 high, float spacing)
    {
        foreach (Vector3 corner in deck)
        {
            yield return new(corner.X, corner.Z);
        }
        for (float x = low.X; x <= high.X; x += spacing)
        {
            for (float z = low.Z; z <= high.Z; z += spacing)
            {
                Vector2 point = new(x, z);
                if (Array.Exists(surface, triangle => triangle.HeightAt(point) is not null))
                {
                    yield return point;
                }
            }
        }
    }

    private readonly record struct Triangle(Vector3 A, Vector3 B, Vector3 C)
    {
        public bool IsWalkable(NavigationMeshSettings settings) => Vector3.Normalize(Vector3.Cross(B - A, C - A)).Y >= MathF.Cos(settings.MaxSlopeRadians);

        public bool IsNear(Vector3 low, Vector3 high)
        {
            Vector3 least = Vector3.Min(A, Vector3.Min(B, C));
            Vector3 most = Vector3.Max(A, Vector3.Max(B, C));
            return least.X <= high.X && most.X >= low.X && least.Z <= high.Z && most.Z >= low.Z;
        }

        /// <summary>The height of the triangle at a point as seen from above, or null beside it.</summary>
        public float? HeightAt(Vector2 point)
        {
            Vector2 toB = new(B.X - A.X, B.Z - A.Z);
            Vector2 toC = new(C.X - A.X, C.Z - A.Z);
            Vector2 to = point - new Vector2(A.X, A.Z);
            float area = Cross(toB, toC);
            if (MathF.Abs(area) < 1e-9f)
            {
                return null;
            }
            float shareOfB = Cross(to, toC) / area;
            float shareOfC = Cross(toB, to) / area;
            return shareOfB >= -Rounding && shareOfC >= -Rounding && shareOfB + shareOfC <= 1 + Rounding ? A.Y + (shareOfB * (B.Y - A.Y)) + (shareOfC * (C.Y - A.Y)) : null;
        }

        private static float Cross(Vector2 one, Vector2 other) => (one.X * other.Y) - (one.Y * other.X);
    }
}
