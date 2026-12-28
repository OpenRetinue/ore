// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;

namespace Ore.Physics.Shapes;

/// <summary>An upright capsule.</summary>
/// <param name="Radius">The radius of the capsule.</param>
/// <param name="Height">The full height with both round ends. Below twice the radius it is a sphere.</param>
// Without the attribute, JSON would skip the constructor of a struct and leave the shape empty.
[method: JsonConstructor]
public readonly record struct CapsuleShape(float Radius, float Height) : IConvexShape
{
    /// <summary>The radius, finite and not negative, in metres.</summary>
    public float Radius { get; } = ShapeSize.Check(Radius);

    /// <summary>The full height with both round ends, finite and not negative, in metres.</summary>
    public float Height { get; } = ShapeSize.Check(Height);

    private float HalfSegment => Math.Max(0, (Height / 2) - Radius);

    /// <inheritdoc />
    public BoundingBox GetBounds(Vector3 position)
    {
        Vector3 extent = new(Radius, HalfSegment + Radius, Radius);
        return new(position - extent, position + extent);
    }

    /// <inheritdoc />
    public Vector3 GetClosestPoint(Vector3 point)
    {
        Vector3 onSegment = new(0, Math.Clamp(point.Y, -HalfSegment, HalfSegment), 0);
        return onSegment + new SphereShape(Radius).GetClosestPoint(point - onSegment);
    }
}
