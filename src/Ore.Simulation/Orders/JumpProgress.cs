// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Orders;

/// <summary>The parts of a jump.</summary>
public enum JumpStage
{
    /// <summary>They stand before the takeoff, see <see cref="JumpTo.WindUpSeconds"/>.</summary>
    WindUp,

    /// <summary>They are in the air.</summary>
    InTheAir,

    /// <summary>They stand after the landing, see <see cref="JumpTo.RecoverySeconds"/>.</summary>
    Recovery,
}

/// <summary>How far somebody is in a jump of their own, such as to fit one clip over all of it.</summary>
/// <param name="Stage">Which part it is.</param>
/// <param name="Seconds">How long this part has lasted.</param>
/// <param name="StageSeconds">How long this part lasts in all, above 0.</param>
public readonly record struct JumpProgress(JumpStage Stage, float Seconds, float StageSeconds)
{
    /// <summary>The share of this part that is over, from 0 to 1.</summary>
    public float Share => Math.Clamp(Seconds / StageSeconds, 0, 1);
}
