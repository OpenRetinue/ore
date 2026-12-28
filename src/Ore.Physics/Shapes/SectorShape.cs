// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;

namespace Ore.Physics.Shapes;

/// <summary>
/// A slice of an upright cylinder, such as the sweep of a sword. Its position is the tip, at half of the height.
/// </summary>
/// <param name="Radius">How far it reaches.</param>
/// <param name="Height">The full height. Half of it is below the position.</param>
/// <param name="Facing">The middle of the slice, as an angle in radians about the vertical: 0 is +Z and a quarter turn +X.</param>
/// <param name="Angle">The whole angle, up to half a turn. A wider slice is not convex: take two, or a cylinder.</param>
// Without the attribute, JSON would skip the constructor of a struct and leave the shape empty.
[method: JsonConstructor]
public readonly record struct SectorShape(float Radius, float Height, float Facing, float Angle) : IConvexShape
{
    /// <summary>How far it reaches, finite and not negative, in metres.</summary>
    public float Radius { get; } = ShapeSize.Check(Radius);

    /// <summary>The full height, finite and not negative, in metres.</summary>
    public float Height { get; } = ShapeSize.Check(Height);

    /// <summary>The middle of the slice as an angle in radians about the vertical, where 0 is +Z. It has to be finite.</summary>
    public float Facing { get; } = float.IsFinite(Facing)
        ? Facing
        : throw new ArgumentOutOfRangeException(nameof(Facing), Facing, "A facing is finite.");

    /// <summary>The whole angle of the slice, from 0 to half a turn, in radians.</summary>
    public float Angle { get; } = Angle is >= 0 and <= MathF.PI
        ? Angle
        : throw new ArgumentOutOfRangeException(nameof(Angle), Angle, "The angle of a slice is from 0 to half a turn.");

    /// <inheritdoc />
    public BoundingBox GetBounds(Vector3 position)
    {
        Vector2 min = Vector2.Zero;
        Vector2 max = Vector2.Zero;
        Add(GetEdge(-1), ref min, ref max);
        Add(GetEdge(1), ref min, ref max);
        foreach (Vector2 axis in (ReadOnlySpan<Vector2>)[Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY])
        {
            if (IsWithinAngle(axis))
            {
                Add(axis, ref min, ref max);
            }
        }
        Vector3 up = new(0, Height / 2, 0);
        return new(
            position - up + (Radius * new Vector3(min.X, 0, min.Y)),
            position + up + (Radius * new Vector3(max.X, 0, max.Y)));
    }

    /// <inheritdoc />
    public Vector3 GetClosestPoint(Vector3 point)
    {
        Vector2 flat = new(point.X, point.Z);
        float height = Math.Clamp(point.Y, -Height / 2, Height / 2);
        if (!IsWithinAngle(flat))
        {
            // Beside the slice, the nearest point is on the nearer of its two straight edges.
            Vector2 middle = GetDirection(Facing);
            float side = (flat.X * middle.Y) - (flat.Y * middle.X) >= 0 ? 1 : -1;
            Vector2 edge = GetEdge(side);
            flat = edge * Math.Clamp(Vector2.Dot(flat, edge), 0, Radius);
        }
        else if (flat.Length() > Radius)
        {
            flat *= Radius / flat.Length();
        }
        return new(flat.X, height, flat.Y);
    }

    private static Vector2 GetDirection(float facing) => new(MathF.Sin(facing), MathF.Cos(facing));

    private static void Add(Vector2 point, ref Vector2 min, ref Vector2 max)
    {
        min = Vector2.Min(min, point);
        max = Vector2.Max(max, point);
    }

    private Vector2 GetEdge(float side) => GetDirection(Facing + (side * Angle / 2));

    private bool IsWithinAngle(Vector2 flat) =>
        Vector2.Dot(flat, GetDirection(Facing)) >= flat.Length() * MathF.Cos(Angle / 2);
}
