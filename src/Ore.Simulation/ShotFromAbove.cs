// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <summary>From where a shot comes down on its target, such as a meteor.</summary>
/// <param name="Height">How far above what it is aimed at, in metres.</param>
/// <param name="SlantRadians">The angle between its way and the upright. It comes from the side of the user.</param>
/// <param name="BeginsBelowRoof">Whether it begins below whatever would stop it on the way.</param>
/// <param name="Radius">The radius of the shot, in metres.</param>
public readonly record struct ShotFromAbove(float Height, float SlantRadians, bool BeginsBelowRoof, float Radius)
{
    private const float LeastWay = 1e-6f;

    // In metres. A point on the ground is not in it.
    private const float OffGround = 0.02f;

    /// <summary>The point from which it leaves.</summary>
    /// <param name="world">The world.</param>
    /// <param name="user">Who shoots.</param>
    /// <param name="target">At whom, or the default for a point.</param>
    /// <param name="point">At what.</param>
    public Vector3 GetPoint(WorldView world, EntityId user, EntityId target, Vector3 point)
    {
        ArgumentNullException.ThrowIfNull(world);
        Vector3 side = (world.GetPlace(user).Position - point) with { Y = 0 };
        if (side.LengthSquared() > LeastWay)
        {
            side = Vector3.Normalize(side);
        }
        else
        {
            (float sin, float cos) = MathF.SinCos(world.GetFacing(user));
            side = new(-sin, 0, -cos);
        }
        Vector3 up = Vector3.UnitY + (side * MathF.Tan(SlantRadians));
        Vector3 start = point + (up * Height);
        if (!BeginsBelowRoof)
        {
            return start;
        }
        up = Vector3.Normalize(up);
        // A door is no roof over itself.
        Vector3 from = (world.TryGetAim(target, out TargetShape shape) && shape.IsVolume ? shape.GetPointTowardMiddle(start) : point) + (up * OffGround);
        Vector3 roof = world.FindFirstSolid(from, start, SolidFor.Shots);
        return roof == start ? start : roof - (up * Math.Min(Radius, Vector3.Distance(from, roof)));
    }
}
