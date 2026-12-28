// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Movement;

/// <summary>Turns somebody towards a direction over several steps. A facing is an angle in radians about the vertical: 0 faces +Z
/// and a quarter turn +X, as in <see cref="Quaternion.CreateFromAxisAngle"/> with <see cref="Vector3.UnitY"/>.</summary>
public static class Turning
{
    // In radians. Less than this cannot be told from facing the direction.
    private const float Tolerance = 1e-3f;

    internal static float? CheckFacing(float? facing) =>
        facing is null || float.IsFinite(facing.Value)
            ? facing
            : throw new ArgumentOutOfRangeException(nameof(facing), facing, "An angle to turn to is finite.");

    /// <param name="facing">The facing now.</param>
    /// <param name="direction">The direction to face, whose height is left out. With none, nothing turns.</param>
    /// <param name="maxRadians">How far to turn at most in this step.</param>
    /// <param name="isFacing">Whether there is nothing more to turn.</param>
    public static float Toward(float facing, Vector3 direction, float maxRadians, out bool isFacing)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxRadians);
        isFacing = true;
        if (direction.X == 0 && direction.Z == 0)
        {
            return facing;
        }
        float target = MathF.Atan2(direction.X, direction.Z);
        float turn = Normalize(target - facing);
        isFacing = Math.Abs(turn) <= maxRadians + Tolerance;
        return isFacing ? target : Normalize(facing + MathF.CopySign(maxRadians, turn));
    }

    /// <summary>The same angle between minus and plus half a turn.</summary>
    internal static float Normalize(float radians) => MathF.IEEERemainder(radians, MathF.Tau);
}
