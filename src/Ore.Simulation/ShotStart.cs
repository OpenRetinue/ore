// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <summary>From where a shot leaves somebody who looks at their target, such as the tip of a staff. Whoever asks for the shot, its aim or its line of sight gets the same point.</summary>
/// <param name="Offset">The place in the frame of the body.</param>
/// <param name="Radius">The radius of the shot, in metres.</param>
[method: JsonConstructor]
public readonly record struct ShotStart(BodyOffset Offset, float Radius)
{
    private const float LeastWay = 1e-6f;

    /// <summary>The point from which it leaves. It is no farther ahead than the target is, so that a staff does not reach past somebody who stands close. If something that stops shots
    /// is between the axis of the body and the place, it leaves from the axis.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Who shoots.</param>
    /// <param name="place">Where they stand or would stand.</param>
    /// <param name="target">At whom, or the default for a point. For themselves they look where they face.</param>
    /// <param name="point">At what, if the target is nobody who is there.</param>
    public Vector3 GetPoint(WorldView world, EntityId who, Vector3 place, EntityId target, Vector3 point)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (target == who)
        {
            return GetPoint(world, who, place, Vector3.Zero, float.PositiveInfinity);
        }
        bool isThere = world.TryGetAim(target, out TargetShape shape);
        Vector3 way = (isThere ? shape.Middle : point) - place;
        return GetPoint(world, who, place, way, isThere ? shape.GetDistanceAlongGround(place, 0) : new Vector2(way.X, way.Z).Length());
    }

    /// <summary>Whether nothing solid is between the point from which it leaves and the target, by the rule of <see cref="WorldView.IsClear(EntityId, EntityId)"/>, or what stands on
    /// the point, by that of <see cref="WorldView.IsClearTo(EntityId, Vector3)"/>.</summary>
    /// <inheritdoc cref="GetPoint(WorldView, EntityId, Vector3, EntityId, Vector3)"/>
    public bool IsClear(WorldView world, EntityId who, Vector3 place, EntityId target, Vector3 point)
    {
        Vector3 from = GetPoint(world, who, place, target, point);
        world.TryGetBody(who, out CylinderShape body);
        return target != default ? world.IsClear(from, target) : world.IsClear(from, point + new Vector3(0, body.Height / 2, 0));
    }

    private Vector3 GetPoint(WorldView world, EntityId who, Vector3 place, Vector3 way, float room)
    {
        Vector3 level = way with { Y = 0 };
        float facing = level.LengthSquared() > LeastWay ? 0 : world.GetFacing(who);
        level = level.LengthSquared() > LeastWay ? Vector3.Normalize(level) : new Vector3(MathF.Sin(facing), 0, MathF.Cos(facing));
        world.TryGetBody(who, out CylinderShape body);
        // A staff can be held up through a low ceiling, and the eyes are always below it.
        Vector3 axis = place + new Vector3(0, Math.Clamp(Offset.Up, 0, WorldView.ShareOfEyes * body.Height), 0);
        Vector3 start = place + (Offset with { Ahead = Math.Min(Offset.Ahead, room) }).Turn(level);
        float length = Vector3.Distance(axis, start);
        return length == 0 || !world.IsClear(axis, start + ((start - axis) * (Radius / length)), SolidFor.Shots) ? axis : start;
    }
}
