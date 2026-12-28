// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics.Shapes;

/// <summary>Makes the box along a line, such as a beam or a charge.</summary>
public static class LineShape
{
    /// <summary>Makes a box whose depth is along a line. Its centre is the middle of the line.</summary>
    /// <param name="way">From one end of the line to the other.</param>
    /// <param name="width">Across the line, level.</param>
    /// <param name="height">Across the line and the width.</param>
    public static BoxShape Create(Vector3 way, float width, float height)
    {
        float length = way.Length();
        if (!(float.IsFinite(length) && length > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(way), way, "A line is finite and not zero.");
        }
        Vector3 direction = way / length;
        Vector3 side = Vector3.Cross(Vector3.UnitY, direction);
        side = side.Length() > 1e-4f ? Vector3.Normalize(side) : Vector3.UnitX;
        Vector3 up = Vector3.Cross(direction, side);
        Matrix4x4 axes = new(
            side.X, side.Y, side.Z, 0,
            up.X, up.Y, up.Z, 0,
            direction.X, direction.Y, direction.Z, 0,
            0, 0, 0, 1);
        return new(new(width, height, length), Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(axes)));
    }
}
