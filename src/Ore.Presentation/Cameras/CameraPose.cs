// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Presentation.Cameras;

/// <summary>How a camera looks at a point.</summary>
/// <param name="Focus">The point, which is in the middle of the picture.</param>
/// <param name="Facing">The level direction in which it looks, as the facing of a body: 0 is +Z and a quarter turn +X.</param>
/// <param name="Tilt">How far down it looks, in radians: 0 is level and a quarter turn straight down.</param>
/// <param name="Distance">From the point, in metres.</param>
public readonly record struct CameraPose(Vector3 Focus, float Facing, float Tilt, float Distance)
{
    /// <summary>Turns -Z, along which a camera looks, to where this one looks. It also holds for straight down.</summary>
    public Quaternion Orientation => Quaternion.CreateFromAxisAngle(Vector3.UnitY, Facing + MathF.PI)
        * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -Tilt);

    /// <summary>Where the camera is.</summary>
    public Vector3 Position => Focus + (Vector3.Transform(Vector3.UnitZ, Orientation) * Distance);
}
