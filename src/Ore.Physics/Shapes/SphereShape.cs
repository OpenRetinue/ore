// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;

namespace Ore.Physics.Shapes;

/// <summary>A sphere around the origin.</summary>
/// <param name="Radius">The radius, in metres.</param>
// Without the attribute, JSON would skip the constructor of a struct and leave the shape empty.
[method: JsonConstructor]
public readonly record struct SphereShape(float Radius) : IConvexShape
{
    /// <summary>The radius, finite and not negative, in metres.</summary>
    public float Radius { get; } = ShapeSize.Check(Radius);

    /// <inheritdoc />
    public BoundingBox GetBounds(Vector3 position) =>
        new(position - new Vector3(Radius), position + new Vector3(Radius));

    /// <inheritdoc />
    public Vector3 GetClosestPoint(Vector3 point)
    {
        float distance = point.Length();
        return distance <= Radius ? point : point * (Radius / distance);
    }
}
