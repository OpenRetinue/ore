// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics;
using Ore.Physics.Shapes;

namespace Ore.Simulation;

/// <summary>The space in which somebody is seen, reached and struck: their body or hitbox, or the box of a volume that has life, such as a door.</summary>
public readonly record struct TargetShape
{
    private readonly CylinderShape _body;
    private readonly BoxShape _box;
    private readonly float _heightOfOwner;

    /// <param name="body">Their body, or the default for a point.</param>
    /// <param name="bottom">Where they stand.</param>
    public TargetShape(CylinderShape body, Vector3 bottom) =>
        (_body, Bottom, Middle) = (body, bottom, bottom + new Vector3(0, body.Height / 2, 0));

    /// <summary>That of a hitbox that stands apart from its owner, who stands at a height.</summary>
    internal TargetShape(CylinderShape hitbox, Vector3 bottom, float heightOfOwner)
        : this(hitbox, bottom) =>
        (IsApart, _heightOfOwner) = (true, heightOfOwner);

    /// <summary>That of a hitbox that is a box, whose owner stands at a height.</summary>
    internal TargetShape(BoxShape hitbox, Vector3 bottom, float heightOfOwner) =>
        (_box, IsBox, Bottom, Middle, IsApart, _heightOfOwner) = (hitbox, true, bottom, bottom + new Vector3(0, hitbox.Size.Y / 2, 0), true, heightOfOwner);

    /// <summary>That of a volume.</summary>
    internal TargetShape(BoxShape box, Vector3 middle) =>
        (_box, IsBox, IsVolume, Bottom, Middle) = (box, true, true, middle - new Vector3(0, box.Size.Y / 2, 0), middle);

    /// <summary>Whether it is a box, of a volume or of a hitbox, and not a cylinder.</summary>
    public bool IsBox { get; }

    /// <summary>Whether it is that of a volume. It is seen and struck at its nearest point, and a body or a hitbox at its middle.</summary>
    public bool IsVolume { get; }

    /// <summary>The middle of its underside, in world coordinates.</summary>
    public Vector3 Bottom { get; }

    /// <summary>The point of the ground below its middle, at the height at which whoever it belongs to stands.</summary>
    public Vector3 OnGround => IsApart ? Bottom with { Y = _heightOfOwner } : Bottom;

    /// <summary>Whether it is a hitbox that stands apart from the place of its owner.</summary>
    internal bool IsApart { get; }

    /// <summary>Its middle, in world coordinates, which for a body is half its height above <see cref="Bottom"/>.</summary>
    public Vector3 Middle { get; }

    /// <summary>The point of it that is nearest to another, or that point if it is inside.</summary>
    public Vector3 GetClosestPoint(Vector3 point) => Middle + GetClosestOffset(point - Middle);

    /// <summary>How far it is from somebody along the ground, or 0 if they touch it.</summary>
    /// <param name="place">Where they stand.</param>
    /// <param name="radius">Half of their width.</param>
    public float GetDistanceAlongGround(Vector3 place, float radius)
    {
        Vector3 to = IsBox ? GetClosestPoint(place with { Y = Middle.Y }) : Bottom;
        return Math.Max(0, new Vector2(to.X - place.X, to.Z - place.Z).Length() - (radius + _body.Radius));
    }

    /// <summary>The box, if it <see cref="IsBox"/>. Its middle is <see cref="Middle"/>.</summary>
    public BoxShape Box => _box;

    /// <summary>The cylinder, if it is no box. Its middle is <see cref="Middle"/>.</summary>
    public CylinderShape Cylinder => _body;

    /// <summary>The part of a hitbox that stands apart to which the way of a shot has to be clear: the middle of a cylinder, and a box without the outermost half of its shortest side. So a long
    /// one is struck at its end while its middle is behind a corner.</summary>
    internal TargetShape Core
    {
        get
        {
            if (!IsBox)
            {
                return new(default(CylinderShape), Middle);
            }
            Vector3 size = _box.Size;
            return new(new BoxShape(size - new Vector3(Math.Min(size.X, Math.Min(size.Y, size.Z))), _box.Orientation), Middle);
        }
    }

    /// <summary>The space that is in this one and in that of another who stands at the same place. Both are bodies.</summary>
    internal TargetShape Within(in TargetShape other) =>
        new(new CylinderShape(Math.Min(_body.Radius, other._body.Radius), Math.Min(_body.Height, other._body.Height)), Bottom);

    // Around the middle, in metres. That of a box is for however it is turned.
    internal float RadiusFromAbove => IsBox ? _box.Size.Length() / 2 : _body.Radius;

    // From the middle, for what is not where it was.
    internal Vector3 GetClosestOffset(Vector3 offset) => IsBox ? _box.GetClosestPoint(offset) : _body.GetClosestPoint(offset);

    /// <summary>Whether a ball that moves comes to it, such as for a blow along a line.</summary>
    /// <param name="start">Where the middle of the ball starts, in world coordinates.</param>
    /// <param name="displacement">How far it moves.</param>
    /// <param name="radius">Its radius in metres.</param>
    /// <param name="hit">The part of the way on which they touch.</param>
    public bool Sweep(Vector3 start, Vector3 displacement, float radius, out SweepHit hit) => Sweep(Middle, start, displacement, radius, out hit, out _);

    internal bool Sweep(Vector3 middle, Vector3 start, Vector3 displacement, float radius, out SweepHit hit, out Vector3 normal) => IsBox
        ? ShapeSweep.SweepSphere(_box, middle, start, displacement, radius, out hit, out normal)
        : ShapeSweep.SweepSphere(_body, middle, start, displacement, radius, out hit, out normal);

    /// <summary>Whether an upright body that moves comes to it. For a box, the body counts as a ball.</summary>
    /// <param name="middle">Where the middle of this one is.</param>
    /// <param name="start">Where the middle of the body starts.</param>
    /// <param name="displacement">How far the body moves.</param>
    /// <param name="body">The body.</param>
    /// <param name="gap">How near is near enough, in metres.</param>
    /// <param name="hit">The part of the way on which they touch.</param>
    internal bool SweepBody(Vector3 middle, Vector3 start, Vector3 displacement, CylinderShape body, float gap, out SweepHit hit) => IsBox
        ? ShapeSweep.SweepSphere(_box, middle, start, displacement, body.Radius + gap, out hit)
        : ShapeSweep.SweepSphere(new CylinderShape(_body.Radius + body.Radius, _body.Height + body.Height), middle, start, displacement, gap, out hit);

    internal BoundingBox GetBounds() => IsBox ? _box.GetBounds(Middle) : _body.GetBounds(Middle);

    /// <summary>Where a blow from a point lands: the middle of a body or a hitbox, and the nearest point of a volume.</summary>
    public Vector3 GetStruckPoint(Vector3 from) => IsVolume ? GetClosestPoint(from) : Middle;

    /// <summary>Where the line from a point to the middle comes to the box.</summary>
    internal Vector3 GetPointTowardMiddle(Vector3 from) =>
        ShapeSweep.SweepPoint(_box, Middle, from, Middle - from, out SweepHit hit) ? from + ((Middle - from) * hit.EnterFraction) : Middle;
}
