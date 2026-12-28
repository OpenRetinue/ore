// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Physics;
using Ore.Physics.Shapes;

namespace Ore.Simulation.Volumes;

/// <summary>The shape of a <see cref="Volume"/>, around its position.</summary>
public readonly record struct VolumeShape
{
    /// <param name="kind">Its kind.</param>
    /// <param name="size">How wide, high and deep it is before it is turned.</param>
    /// <param name="facing">The angle that a box is turned to, as in <see cref="Movement.Turning"/>. Its depth lies that way.</param>
    /// <exception cref="ArgumentException">A number is not finite or a size is negative, something round is not as wide as it is deep,
    /// or it has a facing.</exception>
    [JsonConstructor]
    public VolumeShape(VolumeShapeKind kind, Vector3 size, float facing)
    {
        bool isRound = kind != VolumeShapeKind.Box;
        if (!Enum.IsDefined(kind)
            || !(size.X >= 0 && size.Y >= 0 && size.Z >= 0 && float.IsFinite(size.X + size.Y + size.Z))
            || !float.IsFinite(facing)
            || (isRound && (size.X != size.Z || facing != 0))
            || (kind == VolumeShapeKind.Sphere && size.X != size.Y))
        {
            throw new ArgumentException($"There is no {kind} with the size {size} and the facing {facing}.");
        }
        Kind = kind;
        Size = size;
        Facing = facing;
    }

    /// <summary>Whether it is a sphere, a cylinder or a box.</summary>
    public VolumeShapeKind Kind { get; }

    /// <summary>How wide, high and deep it is in metres, before it is turned.</summary>
    public Vector3 Size { get; }

    /// <summary>The angle that a box is turned to, in radians as in <see cref="Movement.Turning"/>. It is 0 for anything round.</summary>
    public float Facing { get; }

    /// <param name="radius">In metres.</param>
    public static VolumeShape Sphere(float radius) => new(VolumeShapeKind.Sphere, new Vector3(radius * 2), 0);

    /// <param name="radius">In metres.</param>
    /// <param name="height">In metres. Half of it is below the position.</param>
    public static VolumeShape Cylinder(float radius, float height) =>
        new(VolumeShapeKind.Cylinder, new Vector3(radius * 2, height, radius * 2), 0);

    /// <inheritdoc cref="VolumeShape(VolumeShapeKind, Vector3, float)" path="/param"/>
    public static VolumeShape Box(Vector3 size, float facing = 0) => new(VolumeShapeKind.Box, size, facing);

    internal BoundingBox GetBounds(Vector3 position) => Kind switch
    {
        VolumeShapeKind.Sphere => AsSphere.GetBounds(position),
        VolumeShapeKind.Cylinder => AsCylinder.GetBounds(position),
        _ => AsBox.GetBounds(position),
    };

    /// <summary>How far a point is from the shape, or 0 inside it.</summary>
    internal float GetDistance(Vector3 position, Vector3 point) => GetWayFrom(point - position).Length();

    // From the closest point of the shape around the origin.
    private Vector3 GetWayFrom(Vector3 point) => point - GetClosestPoint(point);

    internal Vector3 GetClosestPoint(Vector3 point) => Kind switch
    {
        VolumeShapeKind.Sphere => AsSphere.GetClosestPoint(point),
        VolumeShapeKind.Cylinder => AsCylinder.GetClosestPoint(point),
        _ => AsBox.GetClosestPoint(point),
    };

    /// <summary>Whether a point is in the shape or on its edge.</summary>
    /// <param name="position">The middle of the shape.</param>
    /// <param name="point">The point.</param>
    // By the same measure as SweepPoint.
    public bool Contains(Vector3 position, Vector3 point) => GetDistance(position, point) <= ShapeSweep.Tolerance;

    /// <summary>Finds on which part of its way a point is in the shape.</summary>
    internal bool SweepPoint(Vector3 position, Vector3 start, Vector3 displacement, out SweepHit hit) => Kind switch
    {
        VolumeShapeKind.Sphere => ShapeSweep.SweepSphere(AsSphere, position, start, displacement, 0, out hit),
        VolumeShapeKind.Cylinder => ShapeSweep.SweepSphere(AsCylinder, position, start, displacement, 0, out hit),
        _ => ShapeSweep.SweepPoint(AsBox, position, start, displacement, out hit),
    };

    /// <summary>Finds where a ball touches the surface from outside. One whose middle is inside at the start has come through already.</summary>
    /// <param name="position">The middle of the shape.</param>
    /// <param name="start">Where the middle of the ball starts.</param>
    /// <param name="displacement">How far the ball moves, as the shape sees it.</param>
    /// <param name="radius">The radius of the ball, or 0 for a point.</param>
    /// <param name="fraction">The part of the way after which they touch.</param>
    /// <param name="normal">The direction away from the surface there.</param>
    internal bool TryTouchSurface(Vector3 position, Vector3 start, Vector3 displacement, float radius, out float fraction, out Vector3 normal)
    {
        (fraction, normal) = (0, default);
        Vector3 apart = GetWayFrom(start - position);
        float distance = apart.Length();
        if (distance <= ShapeSweep.Tolerance)
        {
            return false;
        }
        if (distance <= radius + ShapeSweep.Tolerance)
        {
            normal = apart / distance;
            return true;
        }
        SweepHit hit;
        bool touches = Kind switch
        {
            VolumeShapeKind.Sphere => ShapeSweep.SweepSphere(AsSphere, position, start, displacement, radius, out hit, out normal),
            VolumeShapeKind.Cylinder => ShapeSweep.SweepSphere(AsCylinder, position, start, displacement, radius, out hit, out normal),
            _ => ShapeSweep.SweepSphere(AsBox, position, start, displacement, radius, out hit, out normal),
        };
        fraction = hit.EnterFraction;
        return touches;
    }

    [NoAllocation]
    internal BoxShape BoxAround => AsBox;

    private SphereShape AsSphere => new(Size.X / 2);

    private CylinderShape AsCylinder => new(Size.X / 2, Size.Y);

    private BoxShape AsBox => new(Size, Quaternion.CreateFromAxisAngle(Vector3.UnitY, Facing));
}
