// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;

namespace Ore.Physics.Shapes;

/// <summary>
/// A cone, whole or cut off, such as a breath of fire. Its position is the middle of the end at which it starts.
/// </summary>
/// <param name="Axis">From the middle of the one end to the middle of the other.</param>
/// <param name="StartRadius">The radius at the position.</param>
/// <param name="EndRadius">The radius at the other end.</param>
// Without the attribute, JSON would skip the constructor of a struct and leave the shape empty.
[method: JsonConstructor]
public readonly record struct ConeShape(Vector3 Axis, float StartRadius, float EndRadius) : IConvexShape
{
    /// <summary>From the middle of the start to the middle of the other end, in metres. It is finite and not zero.</summary>
    public Vector3 Axis { get; } = float.IsFinite(Axis.Length()) && Axis.Length() > 0
        ? Axis
        : throw new ArgumentOutOfRangeException(nameof(Axis), Axis, "The axis of a cone is finite and not zero.");

    /// <summary>The radius at the position, finite and not negative, in metres.</summary>
    public float StartRadius { get; } = ShapeSize.Check(StartRadius);

    /// <summary>The radius at the other end, finite and not negative, in metres.</summary>
    public float EndRadius { get; } = ShapeSize.Check(EndRadius);

    /// <inheritdoc />
    public BoundingBox GetBounds(Vector3 position)
    {
        if (Axis == default)
        {
            return new(position, position);
        }
        Vector3 direction = Vector3.Normalize(Axis);
        Vector3 disc = Vector3.SquareRoot(Vector3.Max(Vector3.Zero, Vector3.One - (direction * direction)));
        Vector3 start = disc * StartRadius;
        Vector3 end = disc * EndRadius;
        return new(
            position + Vector3.Min(-start, Axis - end),
            position + Vector3.Max(start, Axis + end));
    }

    /// <inheritdoc />
    public Vector3 GetClosestPoint(Vector3 point)
    {
        // A default cone has not been through the constructor. It is a point, as the other default shapes are.
        if (Axis == default)
        {
            return Vector3.Zero;
        }

        // The cone is round, so the plane through its axis and the point is enough: X is along the axis and Y away from it.
        float length = Axis.Length();
        Vector3 direction = Axis / length;
        float along = Vector3.Dot(point, direction);
        Vector3 away = point - (along * direction);
        float distance = away.Length();
        Vector2 local = new(along, distance);
        if (along >= 0 && along <= length && distance <= float.Lerp(StartRadius, EndRadius, along / length))
        {
            return point;
        }
        Vector2 start = new(0, StartRadius);
        Vector2 side = new(length, EndRadius - StartRadius);
        Vector2 closest = start + (side * Math.Clamp(Vector2.Dot(local - start, side) / side.LengthSquared(), 0, 1));
        closest = Nearer(local, closest, new(0, Math.Min(distance, StartRadius)));
        closest = Nearer(local, closest, new(length, Math.Min(distance, EndRadius)));
        Vector3 onAxis = closest.X * direction;
        return distance > 0 ? onAxis + (away * (closest.Y / distance)) : onAxis + (AnyAcross(direction) * closest.Y);
    }

    private static Vector2 Nearer(Vector2 point, Vector2 one, Vector2 other) =>
        Vector2.DistanceSquared(point, other) < Vector2.DistanceSquared(point, one) ? other : one;

    private static Vector3 AnyAcross(Vector3 direction) => Vector3.Normalize(
        Vector3.Cross(direction, Math.Abs(direction.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
}
