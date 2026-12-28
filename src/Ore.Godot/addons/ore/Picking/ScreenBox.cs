// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using Godot;

namespace Ore.Godot;

/// <summary>The box on the screen around the corners of something in space, for a pointer that is beside it.</summary>
internal static class ScreenBox
{
    /// <summary>Finds the box. There is none if a corner is behind the camera, such as when it is beside or in the thing.</summary>
    public static bool TryGet(Camera3D camera, ReadOnlySpan<Vector3> corners, out Rect2 box)
    {
        box = default;
        for (int index = 0; index < corners.Length; index++)
        {
            if (camera.IsPositionBehind(corners[index]))
            {
                return false;
            }
            Vector2 point = camera.UnprojectPosition(corners[index]);
            box = index == 0 ? new Rect2(point, Vector2.Zero) : box.Expand(point);
        }
        return true;
    }

    /// <summary>How far a point is beside a box, in pixels, or 0 inside it.</summary>
    public static float DistanceTo(this Rect2 box, Vector2 point) => point.DistanceTo(point.Clamp(box.Position, box.End));
}
