// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics.Shapes;

/// <summary>Moves a sphere past a shape.</summary>
public static class ShapeSweep
{
    /// <summary>In metres. A sphere that comes this near to a shape touches it.</summary>
    public const float Tolerance = 1e-4f;

    // In metres.
    private const float LookBack = 0.01f;

    // A few steps are enough unless the sphere only grazes the shape, where each step halves what is left.
    private const int MaxSteps = 32;

    /// <summary>Finds whether and when a moving sphere touches a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="position">Where the centre of the shape is.</param>
    /// <param name="start">Where the centre of the sphere starts.</param>
    /// <param name="displacement">
    /// How far the sphere moves. If the shape moves too, its own displacement is taken off.
    /// </param>
    /// <param name="radius">The radius of the sphere, or 0 for a point.</param>
    /// <param name="hit">The part of the way on which they touch.</param>
    public static bool SweepSphere<TShape>(
        in TShape shape, Vector3 position, Vector3 start, Vector3 displacement, float radius, out SweepHit hit)
        where TShape : IConvexShape =>
        Sweep(shape, start - position, displacement, radius, out hit, out _);

    /// <summary>Finds whether and when a moving sphere touches a shape, and the direction of the surface it touches.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="position">Where the centre of the shape is.</param>
    /// <param name="start">Where the centre of the sphere starts.</param>
    /// <param name="displacement">How far the sphere moves. If the shape moves too, its own displacement is taken off.</param>
    /// <param name="radius">The radius of the sphere, or 0 for a point.</param>
    /// <param name="hit">The part of the way on which they touch.</param>
    /// <param name="normal">The direction away from the surface that is touched, of length 1. For a centre that starts inside, the way back
    /// is all that is known.</param>
    public static bool SweepSphere<TShape>(
        in TShape shape,
        Vector3 position,
        Vector3 start,
        Vector3 displacement,
        float radius,
        out SweepHit hit,
        out Vector3 normal)
        where TShape : IConvexShape
    {
        Vector3 from = start - position;
        if (!Sweep(shape, from, displacement, radius, out hit, out normal))
        {
            return false;
        }
        if (normal == default)
        {
            normal = Vector3.UnitY;
            if (displacement != Vector3.Zero)
            {
                // It can have come to the surface just before, so look from a little earlier.
                Vector3 way = Vector3.Normalize(displacement);
                FindEnter(shape, from - (way * LookBack), way * LookBack, radius, out _, out normal);
                normal = normal == default ? -way : normal;
            }
        }
        return true;
    }

    /// <summary>Finds on which part of its way a point is in a box, by the planes of its sides after Kay and Kajiya (1986). Unlike steps towards the
    /// closest point, this is as exact for a way that hardly nears a long side.</summary>
    /// <inheritdoc cref="SweepSphere{TShape}(in TShape, Vector3, Vector3, Vector3, float, out SweepHit)"/>
    public static bool SweepPoint(in BoxShape shape, Vector3 position, Vector3 start, Vector3 displacement, out SweepHit hit)
    {
        // A default box has no orientation.
        Quaternion toBox = shape.Orientation == default ? Quaternion.Identity : Quaternion.Conjugate(shape.Orientation);
        Vector3 from = Vector3.Transform(start - position, toBox);
        Vector3 way = Vector3.Transform(displacement, toBox);
        Vector3 half = (shape.Size / 2) + new Vector3(Tolerance);
        (float enter, float exit) = (0, 1);
        hit = default;
        for (int axis = 0; axis < 3; axis++)
        {
            if (way[axis] == 0)
            {
                if (Math.Abs(from[axis]) > half[axis])
                {
                    return false;
                }
                continue;
            }
            float one = (-half[axis] - from[axis]) / way[axis];
            float other = (half[axis] - from[axis]) / way[axis];
            enter = Math.Max(enter, Math.Min(one, other));
            exit = Math.Min(exit, Math.Max(one, other));
        }
        if (enter > exit)
        {
            return false;
        }
        hit = new(enter, exit);
        return true;
    }

    private static bool Sweep<TShape>(
        in TShape shape, Vector3 from, Vector3 displacement, float radius, out SweepHit hit, out Vector3 normal)
        where TShape : IConvexShape
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        hit = default;
        if (!FindEnter(shape, from, displacement, radius, out float enter, out normal))
        {
            return false;
        }
        // Where a way is left is where the way back is entered.
        hit = FindEnter(shape, from + displacement, -displacement, radius, out float back, out _)
            ? new(enter, Math.Max(enter, 1 - back))
            : new(enter, enter);
        return true;
    }

    // Ray casting against a convex shape after G. van den Bergen (2004). The plane through the closest point, square to
    // the direction in which it lies, has the whole shape behind it, so the sphere can advance to that plane.
    private static bool FindEnter<TShape>(
        in TShape shape, Vector3 from, Vector3 displacement, float radius, out float fraction, out Vector3 normal)
        where TShape : IConvexShape
    {
        fraction = 0;
        normal = default;
        for (int step = 0; step < MaxSteps; step++)
        {
            Vector3 center = from + (displacement * fraction);
            Vector3 apart = center - shape.GetClosestPoint(center);
            float distance = apart.Length();
            if (distance <= radius + Tolerance)
            {
                // So near to the surface the rest is rounding, and the direction of the step before is the right one.
                // One that starts there has none.
                normal = distance > 10 * Tolerance ? apart / distance : normal;
                return true;
            }
            normal = apart / distance;
            float approach = -Vector3.Dot(normal, displacement);
            if (approach <= 0)
            {
                return false;
            }
            fraction += (distance - radius) / approach;
            if (fraction > 1)
            {
                return false;
            }
        }
        return false;
    }
}
