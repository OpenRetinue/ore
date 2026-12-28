// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using Ore.Simulation.Movement;

namespace Ore.Presentation;

/// <summary>How somebody goes as seen from themselves, for the animation of their feet. It has only what they do by their own will,
/// so the feet are at rest while somebody is pushed or thrown. It changes at once when they start or stop, so an animation should
/// blend from one to the next.</summary>
/// <param name="ForwardSpeed">In metres per second along the ground, and negative for whoever goes backward.</param>
/// <param name="RightSpeed">In metres per second along the ground, and negative for whoever goes to their left.</param>
/// <param name="TurnRate">In radians per second, and positive to the left. Whatever turns the body counts.</param>
public readonly record struct Locomotion(float ForwardSpeed, float RightSpeed, float TurnRate)
{
    /// <param name="change">What the last step did to the body. A body that the step did not change goes on as before.</param>
    /// <param name="ticksPerSecond">How many steps a second has.</param>
    public static Locomotion From(in BodyChange change, int ticksPerSecond)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ticksPerSecond);
        (float sin, float cos) = MathF.SinCos(change.Facing);
        Vector3 velocity = change.Velocity;
        return new(
            (velocity.X * sin) + (velocity.Z * cos),
            (velocity.Z * sin) - (velocity.X * cos),
            MathF.IEEERemainder(change.Facing - change.FacingBefore, MathF.Tau) * ticksPerSecond);
    }
}
