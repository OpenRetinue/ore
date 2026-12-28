// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;

namespace Ore.Godot;

/// <summary>Turns the vectors and rotations of ORE, which are those of System.Numerics, into those of Godot and back. Both have the same axes and units.</summary>
public static class NumericsConversions
{
    /// <summary>Gives a point or a direction of the world as Godot takes it.</summary>
    /// <param name="vector">The point, in metres, or the direction.</param>
    public static Vector3 ToGodot(this System.Numerics.Vector3 vector) => new(vector.X, vector.Y, vector.Z);

    /// <summary>Gives a rotation of the world as Godot takes it.</summary>
    /// <param name="turn">The rotation.</param>
    public static Quaternion ToGodot(this System.Numerics.Quaternion turn) => new(turn.X, turn.Y, turn.Z, turn.W);

    /// <summary>Gives a point or a direction of Godot as the world takes it.</summary>
    /// <param name="vector">The point, in metres, or the direction.</param>
    public static System.Numerics.Vector3 ToNumerics(this Vector3 vector) => new(vector.X, vector.Y, vector.Z);

    /// <summary>Gives a rotation of Godot as the world takes it.</summary>
    /// <param name="turn">The rotation.</param>
    public static System.Numerics.Quaternion ToNumerics(this Quaternion turn) => new(turn.X, turn.Y, turn.Z, turn.W);
}
