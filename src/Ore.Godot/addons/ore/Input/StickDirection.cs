// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using System;
using Godot;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;

namespace Ore.Godot;

/// <summary>Turns a stick, or keys that stand for one, into a direction in the world, such as for a <see cref="SteerOrder"/>.</summary>
public static class StickDirection
{
    /// <summary>Gives where a stick points as seen from the camera.</summary>
    /// <param name="stick">As from <see cref="Input.GetVector"/> with left, right, forward and back.</param>
    /// <param name="camera">The <see cref="Node3D.GlobalBasis"/> of the camera, whose right is that of the stick.</param>
    /// <param name="direction">The angle, as in <see cref="Turning"/>.</param>
    /// <param name="shareOfSpeed">How far out the stick is, up to 1.</param>
    /// <returns>Whether it points anywhere.</returns>
    public static bool TryGet(Vector2 stick, Basis camera, out float direction, out float shareOfSpeed)
    {
        // Upright, so that it also works for a camera that looks straight down.
        Vector3 right = new Vector3(camera.X.X, 0, camera.X.Z).Normalized();
        Vector3 way = (right * stick.X) - (Vector3.Up.Cross(right) * stick.Y);
        bool isPointing = !way.IsZeroApprox();
        (direction, shareOfSpeed) = isPointing ? (MathF.Atan2(way.X, way.Z), Math.Min(1, stick.Length())) : (0, 0);
        return isPointing;
    }
}
