// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Physics;
using Ore.Physics.Shapes;

namespace Ore.Simulation;

/// <summary>The space in which projectiles and areas reach somebody, in place of their body: an upright cylinder on the ground on which they stand, or apart from there, or a box that turns with their
/// facing.</summary>
public readonly record struct Hitbox
{
    /// <summary>A cylinder.</summary>
    /// <param name="radius">The radius, above 0 and finite, in metres.</param>
    /// <param name="height">The full height, finite, in metres. Without an <see cref="Offset"/> it is at least half that of the body, so that the middle of the body, at which all aim, is in it. With one it
    /// is above 0.</param>
    public Hitbox(float radius, float height)
        : this(radius, height, null)
    {
    }

    /// <summary>A box, which always stands apart: all aim at its own middle.</summary>
    /// <param name="size">How wide, high and deep it is, each above 0 and finite, in metres. Its depth lies the way that its owner faces.</param>
    public Hitbox(Vector3 size)
        : this(0, 0, size)
    {
    }

    // Without the attribute, JSON would skip the constructor of a struct.
    [JsonConstructor]
    internal Hitbox(float radius = 0, float height = 0, Vector3? size = null) => (Radius, Height, Size) = (radius, height, size);

    /// <summary>The radius of a cylinder, finite and not negative, in metres. It is 0 for a box.</summary>
    public float Radius { get; init => field = new CylinderShape(value, 0).Radius; }

    /// <summary>The full height of a cylinder, finite and not negative, in metres. It is 0 for a box.</summary>
    public float Height { get; init => field = new CylinderShape(0, value).Height; }

    /// <summary>How wide, high and deep a box is, in metres, or null for a cylinder.</summary>
    public Vector3? Size { get; init => field = value is { } size ? new BoxShape(size, Quaternion.Identity).Size : null; }

    /// <summary>Where the middle of its underside is, from the place of its owner and turned with their facing, or null for that place. It is finite. With one, all aim at the middle of the hitbox.</summary>
    public BodyOffset? Offset
    {
        get;
        init => field = value is not { } given || float.IsFinite(given.Turn(Vector3.UnitZ).LengthSquared())
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), value, "An offset is finite.");
    }

    /// <summary>Whether all aim at its own middle and not at that of the body, as for one with an <see cref="Offset"/> and for each box.</summary>
    [JsonIgnore]
    public bool IsApart => Size is not null || Offset is not null;

    internal CylinderShape Cylinder => new(Radius, Height);

    internal float FullHeight => Size?.Y ?? Height;

    // How far it is from its middle to the side at most, however it is turned.
    internal float HalfWidth => Size is { } size ? new Vector2(size.X, size.Z).Length() / 2 : Radius;

    /// <summary>Whether a body can have it.</summary>
    internal bool Fits(CylinderShape body) =>
        Size is { } size ? Vector3.GreaterThanAll(size, Vector3.Zero) && Radius == 0 && Height == 0 : Radius > 0 && (Offset is null ? Height >= body.Height / 2 : Height > 0);

    /// <summary>Where it is while its owner stands and faces somehow.</summary>
    /// <param name="place">Where they stand.</param>
    /// <param name="facing">The way they face, as in <see cref="Movement.Turning"/>.</param>
    public TargetShape At(Vector3 place, float facing)
    {
        if (!IsApart)
        {
            return new(Cylinder, place);
        }
        Vector3 bottom = place + (Offset ?? default).Turn(new Vector3(MathF.Sin(facing), 0, MathF.Cos(facing)));
        return Size is { } size ? new(new BoxShape(size, Quaternion.CreateFromAxisAngle(Vector3.UnitY, facing)), bottom, place.Y) : new(Cylinder, bottom, place.Y);
    }

    /// <summary>What it can touch, however its owner faces.</summary>
    /// <param name="place">Where they stand.</param>
    /// <param name="ball">The radius of the ball around its middle, or 0.</param>
    internal BoundingBox GetBounds(Vector3 place, float ball = 0)
    {
        BodyOffset offset = Offset ?? default;
        float aside = new Vector2(offset.Ahead, offset.Right).Length() + Math.Max(HalfWidth, ball);
        // A cylinder that is wider than high counts as a ball, see ShapeReach.
        Vector3 beyond = new(aside, Math.Max(0, Math.Max(ball, Radius) - (FullHeight / 2)), aside);
        Vector3 bottom = place + new Vector3(0, offset.Up, 0);
        return new(bottom - beyond, bottom + beyond + new Vector3(0, FullHeight, 0));
    }
}
