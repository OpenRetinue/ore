// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;

namespace Ore.Physics.Shapes;

/// <summary>An upright cylinder.</summary>
// Without the attribute, JSON would skip the constructor of a struct and leave the shape empty.
[method: JsonConstructor]
public readonly record struct CylinderShape(float Radius, float Height) : IConvexShape
{
    /// <summary>The radius, finite and not negative, in metres.</summary>
    public float Radius { get; } = ShapeSize.Check(Radius);

    /// <summary>The full height, finite and not negative, in metres.</summary>
    public float Height { get; } = ShapeSize.Check(Height);

    /// <inheritdoc />
    public BoundingBox GetBounds(Vector3 position)
    {
        Vector3 extent = new(Radius, Height / 2, Radius);
        return new(position - extent, position + extent);
    }

    /// <inheritdoc />
    public Vector3 GetClosestPoint(Vector3 point)
    {
        Vector3 closest = new SphereShape(Radius).GetClosestPoint(new(point.X, 0, point.Z));
        closest.Y = Math.Clamp(point.Y, -Height / 2, Height / 2);
        return closest;
    }
}
