// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>Where a blow left from, for <c>bearing</c>, <c>behind</c>, <c>height</c> and <c>distance</c>.</summary>
/// <param name="Point">The point, in world coordinates.</param>
/// <param name="Ground">How high the ground is under whoever it left, from which <c>height</c> and <c>distance</c> count to the ground under the target. Null if it left nobody, as a
/// shot that was turned away: they then count from the point to the middle of the target.</param>
[method: JsonConstructor]
public readonly record struct BlowStart(Vector3 Point, float? Ground = null)
{
    /// <summary>That of a blow that leaves somebody at a point, such as at their shoulders.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Whom it leaves.</param>
    /// <param name="point">The point.</param>
    public static BlowStart Of(WorldView world, EntityId who, Vector3 point)
    {
        ArgumentNullException.ThrowIfNull(world);
        return new(point, world.TryGetTarget(who, out TargetShape shape) ? shape.Bottom.Y : null);
    }
}
