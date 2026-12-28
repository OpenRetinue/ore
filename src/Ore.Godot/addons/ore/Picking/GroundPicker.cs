// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using Godot;
using Ore.Navigation;
using Ore.Physics;

namespace Ore.Godot;

/// <summary>Finds the point of the ground under the mouse.</summary>
public static class GroundPicker
{
    /// <param name="camera">What the player looks through.</param>
    /// <param name="screenPoint">Where the mouse is, as <see cref="InputEventMouse.Position"/> tells in a viewport.</param>
    /// <param name="ground">What is solid in the level. Without it, the ground counts as level, which is wrong on stairs and on
    /// another floor.</param>
    /// <param name="height">The height of the level ground in metres, such as that of whoever gets the order. With a solid ground it
    /// does not count.</param>
    /// <param name="place">The point, also on a wall or a roof, where nobody may be able to stand.</param>
    /// <returns>Whether there is anything in the direction of the mouse.</returns>
    public static bool TryPick(Camera3D camera, Vector2 screenPoint, ISolidGround? ground, float height, out NavigationPlace place)
    {
        ArgumentNullException.ThrowIfNull(camera);
        Vector3 start = camera.ProjectRayOrigin(screenPoint);
        Vector3 way = camera.ProjectRayNormal(screenPoint) * camera.Far;
        float share;
        if (ground is null)
        {
            share = (height - start.Y) / way.Y;
        }
        else
        {
            share = ground.SweepSphere(start.ToNumerics(), way.ToNumerics(), radius: 0, SolidFor.Walls, out SolidHit hit)
                ? hit.Fraction
                : float.PositiveInfinity;
        }
        place = new((start + (way * share)).ToNumerics());
        // At 0 the camera is in something solid. A level ray never meets level ground.
        return share is > 0 and <= 1;
    }
}
