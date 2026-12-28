// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Presentation.Bodies;
using Ore.Simulation;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Presentation.Scenes;

/// <summary>Finds what the places of a scene are for a body that turns a part of itself there.</summary>
internal static class SceneTargets
{
    /// <summary>Finds it, or gives null for what is away or nowhere. A prop is given as it is, since the host knows where it is drawn.</summary>
    /// <param name="world">The world.</param>
    /// <param name="at">The place.</param>
    /// <param name="second">The other end if it is between two, or null.</param>
    public static BodyTarget? Find(WorldView world, in CameraPlace at, out SecondTarget? second)
    {
        second = null;
        if (at.Second is { } other)
        {
            if (Find(world, new CameraPlace(other.Of, other.Point) { Bone = other.Bone }, out _) is not { } end)
            {
                return null;
            }
            second = new(end, at.Share);
        }
        if (at.Point is { } point)
        {
            return new BodyTarget(point + new Vector3(0, world.TryGetPlace(at.HeightOf, out NavigationPlace stands) && world.TryGetAim(at.HeightOf, out TargetShape shape) ? shape.Middle.Y - stands.Position.Y : 0, 0));
        }
        if (world.IsAway(at.Of))
        {
            return null;
        }
        if (at.Bone is { } bone)
        {
            return new BodyTarget(at.Of, bone);
        }
        if (at.Offset is { } offset)
        {
            return FindMiddle(world, at.Of) is { } middle ? new BodyTarget(middle.Position + Vector3.Transform(offset * new Vector3(-1, 1, 1), Quaternion.CreateFromAxisAngle(Vector3.UnitY, middle.Facing))) : null;
        }
        return new BodyTarget(at.Of);
    }

    /// <summary>Finds where it is in the picture, or gives null for what is away or nowhere.</summary>
    /// <param name="world">The world.</param>
    /// <param name="at">The place.</param>
    /// <param name="find">Gives where a place or a bone is in the picture, or null if it is not there.</param>
    public static Vector3? FindPoint(WorldView world, in CameraPlace at, Func<BodyTarget, Vector3?> find) =>
        at.IsNowhere || Find(world, at, out SecondTarget? second) is not { } target ? null
        : second is { } other ? other.FindPoint(find(target), find(other.At)) : find(target);

    private static (Vector3 Position, float Facing)? FindMiddle(WorldView world, EntityId of) =>
        world.IsVolume(of) ? (world.GetVolume(of).Position, world.GetVolume(of).Shape.Facing)
        : world.TryGetPlace(of, out _) && world.TryGetAim(of, out TargetShape shape) ? (shape.Middle, world.GetFacing(of))
        : world.TryGetPosition(of, out Vector3 position) ? (position, 0) : null;
}
