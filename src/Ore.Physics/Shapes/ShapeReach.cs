// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics.Shapes;

/// <summary>Whether a shape reaches somebody, whose whole body counts and not only its middle.</summary>
public static class ShapeReach
{
    /// <summary>
    /// Whether a shape touches somebody. Their cylinder counts with round ends, so one that is wider than high counts as a sphere.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <param name="position">Where the shape is.</param>
    /// <param name="body">Their body.</param>
    /// <param name="bodyCenter">Where the middle of the body is.</param>
    public static bool Touches<TShape>(TShape shape, Vector3 position, CylinderShape body, Vector3 bodyCenter)
        where TShape : IConvexShape
    {
        // Such a body is all that a sphere passes on its way from the lower round end to the upper one.
        Vector3 half = new(0, Math.Max(0, (body.Height / 2) - body.Radius), 0);
        return ShapeSweep.SweepSphere(shape, position, bodyCenter - half, half * 2, body.Radius, out _);
    }

    /// <summary>The bounds of all that <see cref="Touches{TShape}(TShape, Vector3, CylinderShape, Vector3)"/> counts as somebody. One that is wider than high reaches above and below its cylinder.</summary>
    /// <param name="body">Their body.</param>
    /// <param name="bodyCenter">Where the middle of the body is.</param>
    public static BoundingBox GetBounds(CylinderShape body, Vector3 bodyCenter)
    {
        Vector3 extent = new(body.Radius, Math.Max(body.Height / 2, body.Radius), body.Radius);
        return new(bodyCenter - extent, bodyCenter + extent);
    }

    /// <summary>Whether two boxes touch, by the axes that can separate them after Gottschalk, Lin and Manocha (1996).</summary>
    /// <param name="shape">The one box.</param>
    /// <param name="position">Where its middle is.</param>
    /// <param name="other">The other box.</param>
    /// <param name="otherPosition">Where the middle of the other is.</param>
    public static bool Touches(in BoxShape shape, Vector3 position, in BoxShape other, Vector3 otherPosition)
    {
        // Two sides that are nearly parallel have no axis of their own.
        const float LeastAxis = 1e-6f;
        Vector3 apart = otherPosition - position;
        for (int side = 0; side < 3; side++)
        {
            if (Separates(GetSide(shape, side), shape, other, apart) || Separates(GetSide(other, side), shape, other, apart))
            {
                return false;
            }
            for (int otherSide = 0; otherSide < 3; otherSide++)
            {
                Vector3 axis = Vector3.Cross(GetSide(shape, side), GetSide(other, otherSide));
                if (axis.LengthSquared() > LeastAxis && Separates(Vector3.Normalize(axis), shape, other, apart))
                {
                    return false;
                }
            }
        }
        return true;
    }

    private static bool Separates(Vector3 axis, in BoxShape shape, in BoxShape other, Vector3 apart) =>
        Math.Abs(Vector3.Dot(apart, axis)) > GetExtent(shape, axis) + GetExtent(other, axis) + ShapeSweep.Tolerance;

    private static float GetExtent(in BoxShape shape, Vector3 axis)
    {
        float extent = 0;
        for (int side = 0; side < 3; side++)
        {
            extent += shape.Size[side] / 2 * Math.Abs(Vector3.Dot(GetSide(shape, side), axis));
        }
        return extent;
    }

    private static Vector3 GetSide(in BoxShape shape, int side)
    {
        Vector3 unit = side switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ };
        // A default box has no orientation.
        return shape.Orientation == default ? unit : Vector3.Transform(unit, shape.Orientation);
    }
}
