// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics.Shapes;

namespace Ore.Physics.Bepu;

/// <summary>A flat triangle, for a sweep or a box against a mesh.</summary>
internal readonly record struct TriangleShape(Vector3 A, Vector3 B, Vector3 C) : IConvexShape
{
    // The square of the sine of the angle at A. Below it, the areas below are lost to rounding.
    private const float LeastWidth = 1e-3f;

    public BoundingBox GetBounds(Vector3 position) =>
        new(position + Vector3.Min(A, Vector3.Min(B, C)), position + Vector3.Max(A, Vector3.Max(B, C)));

    // After T. Akenine-Möller, Fast 3D Triangle-Box Overlap Testing (2001): they are apart if they are so along an axis of the box, the normal of the triangle, or
    // what is square to an edge of each.
    public bool Touches(in BoundingBox box)
    {
        Vector3 center = (box.Min + box.Max) / 2;
        Vector3 half = ((box.Max - box.Min) / 2) + new Vector3(ShapeSweep.Tolerance);
        TriangleShape moved = new(A - center, B - center, C - center);
        BoundingBox bounds = moved.GetBounds(Vector3.Zero);
        if (Vector3.GreaterThanAny(bounds.Min, half) || Vector3.LessThanAny(bounds.Max, -half))
        {
            return false;
        }
        Vector3 ab = B - A;
        Vector3 bc = C - B;
        Vector3 ca = A - C;
        return !moved.IsApart(Vector3.Cross(ab, bc), half) && !moved.IsApartAcross(ab, half) && !moved.IsApartAcross(bc, half) && !moved.IsApartAcross(ca, half);
    }

    private bool IsApartAcross(Vector3 edge, Vector3 half) =>
        IsApart(new(0, -edge.Z, edge.Y), half) || IsApart(new(edge.Z, 0, -edge.X), half) || IsApart(new(-edge.Y, edge.X, 0), half);

    private bool IsApart(Vector3 axis, Vector3 half)
    {
        float a = Vector3.Dot(axis, A);
        float b = Vector3.Dot(axis, B);
        float c = Vector3.Dot(axis, C);
        float reach = Vector3.Dot(Vector3.Abs(axis), half);
        return Math.Min(a, Math.Min(b, c)) > reach || Math.Max(a, Math.Max(b, c)) < -reach;
    }

    // After C. Ericson, Real-Time Collision Detection (2005), 5.1.5. The corners are tried first, then the edges.
    public Vector3 GetClosestPoint(Vector3 point)
    {
        Vector3 ab = B - A;
        Vector3 ac = C - A;
        if (Vector3.Cross(ab, ac).LengthSquared() <= LeastWidth * ab.LengthSquared() * ac.LengthSquared())
        {
            return GetClosestPointOfSliver(point);
        }
        float abFromA = Vector3.Dot(ab, point - A);
        float acFromA = Vector3.Dot(ac, point - A);
        if (abFromA <= 0 && acFromA <= 0)
        {
            return A;
        }
        float abFromB = Vector3.Dot(ab, point - B);
        float acFromB = Vector3.Dot(ac, point - B);
        if (abFromB >= 0 && acFromB <= abFromB)
        {
            return B;
        }
        float abFromC = Vector3.Dot(ab, point - C);
        float acFromC = Vector3.Dot(ac, point - C);
        if (acFromC >= 0 && abFromC <= acFromC)
        {
            return C;
        }
        float areaC = (abFromA * acFromB) - (abFromB * acFromA);
        if (areaC <= 0 && abFromA >= 0 && abFromB <= 0 && abFromA > abFromB)
        {
            return A + (ab * (abFromA / (abFromA - abFromB)));
        }
        float areaB = (abFromC * acFromA) - (abFromA * acFromC);
        if (areaB <= 0 && acFromA >= 0 && acFromC <= 0)
        {
            return A + (ac * (acFromA / (acFromA - acFromC)));
        }
        float areaA = (abFromB * acFromC) - (abFromC * acFromB);
        float towardsC = acFromB - abFromB;
        float towardsB = abFromC - acFromC;
        if (areaA <= 0 && towardsC >= 0 && towardsB >= 0)
        {
            return B + ((C - B) * (towardsC / (towardsC + towardsB)));
        }
        return A + (((ab * areaB) + (ac * areaC)) / (areaA + areaB + areaC));
    }

    // The corners can lie in a line, as level tools export them. Then the triangle is its edges.
    private Vector3 GetClosestPointOfSliver(Vector3 point)
    {
        (double X, double Y, double Z) ab = Subtract(B, A);
        (double X, double Y, double Z) ac = Subtract(C, A);
        (double X, double Y, double Z) ap = Subtract(point, A);
        (double X, double Y, double Z) normal = Cross(ab, ac);
        double area = Dot(normal, normal);
        if (area > 1e-13 * Dot(ab, ab) * Dot(ac, ac))
        {
            double towardsB = Dot(Cross(ap, ac), normal) / area;
            double towardsC = Dot(Cross(ab, ap), normal) / area;
            if (towardsB >= 0 && towardsC >= 0 && towardsB + towardsC <= 1)
            {
                return A + ((B - A) * (float)towardsB) + ((C - A) * (float)towardsC);
            }
        }
        Vector3 closest = GetClosestPointOfEdge(A, B, point);
        foreach (Vector3 other in (ReadOnlySpan<Vector3>)[GetClosestPointOfEdge(B, C, point), GetClosestPointOfEdge(C, A, point)])
        {
            closest = Vector3.DistanceSquared(other, point) < Vector3.DistanceSquared(closest, point) ? other : closest;
        }
        return closest;
    }

    private static Vector3 GetClosestPointOfEdge(Vector3 start, Vector3 end, Vector3 point)
    {
        Vector3 edge = end - start;
        float length = edge.LengthSquared();
        return length > 0 ? start + (edge * Math.Clamp(Vector3.Dot(point - start, edge) / length, 0, 1)) : start;
    }

    private static (double X, double Y, double Z) Subtract(Vector3 left, Vector3 right) =>
        ((double)left.X - right.X, (double)left.Y - right.Y, (double)left.Z - right.Z);

    private static (double X, double Y, double Z) Cross((double X, double Y, double Z) left, (double X, double Y, double Z) right) =>
        ((left.Y * right.Z) - (left.Z * right.Y), (left.Z * right.X) - (left.X * right.Z), (left.X * right.Y) - (left.Y * right.X));

    private static double Dot((double X, double Y, double Z) left, (double X, double Y, double Z) right) =>
        (left.X * right.X) + (left.Y * right.Y) + (left.Z * right.Z);
}
