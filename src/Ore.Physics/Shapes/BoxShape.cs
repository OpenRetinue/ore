// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;

namespace Ore.Physics.Shapes;

/// <param name="Size">The full length along each axis of the box.</param>
/// <param name="Orientation">How the box is turned. It has to be normalized.</param>
// Without the attribute, JSON would skip the constructor of a struct and leave the shape empty.
[method: JsonConstructor]
public readonly record struct BoxShape(Vector3 Size, Quaternion Orientation) : IConvexShape
{
    // Enough for an orientation that was written with four digits.
    private const float NormalizedTolerance = 1e-3f;

    /// <summary>The full length along each axis, each finite and not negative.</summary>
    public Vector3 Size { get; } =
        new(ShapeSize.Check(Size.X), ShapeSize.Check(Size.Y), ShapeSize.Check(Size.Z));

    /// <summary>How the box is turned, as a normalized quaternion.</summary>
    public Quaternion Orientation { get; } =
        Math.Abs(Orientation.LengthSquared() - 1) <= NormalizedTolerance
            ? Orientation
            : throw new ArgumentException($"The orientation is not normalized: {Orientation}.", nameof(Orientation));

    /// <inheritdoc />
    public BoundingBox GetBounds(Vector3 position)
    {
        Vector3 half = Size / 2;
        Vector3 extent = Vector3.Abs(Vector3.Transform(new(half.X, 0, 0), Orientation))
            + Vector3.Abs(Vector3.Transform(new(0, half.Y, 0), Orientation))
            + Vector3.Abs(Vector3.Transform(new(0, 0, half.Z), Orientation));
        return new(position - extent, position + extent);
    }

    /// <inheritdoc />
    public Vector3 GetClosestPoint(Vector3 point)
    {
        // A default box has not been through the constructor. It is a point, as the other default shapes are.
        if (Orientation == default)
        {
            return Vector3.Zero;
        }
        Vector3 local = Vector3.Transform(point, Quaternion.Conjugate(Orientation));
        Vector3 closest = Vector3.Clamp(local, -Size / 2, Size / 2);
        return closest == local ? point : Vector3.Transform(closest, Orientation);
    }
}
