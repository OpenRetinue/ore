// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Decisions;

/// <summary>How much later a brain reacts to news of a friend the farther away that friend is, on top of <see cref="Brain.ReactionSeconds"/>. So a crowd reacts from where
/// something happened outwards, and does not think all in the same step. What happens to the actor itself, and what they see by themselves, does not wait for it.</summary>
public sealed record NewsDelay
{
    /// <summary>Within this distance to the friend, in metres, only <see cref="SpreadSeconds"/> counts.</summary>
    public float FreeMeters { get; init; } = 3;

    /// <summary>The delay for each metre beyond <see cref="FreeMeters"/>.</summary>
    public float SecondsPerMeter { get; init; } = 0.015f;

    /// <summary>The longest delay by the distance.</summary>
    public float MostSeconds { get; init; } = 0.25f;

    /// <summary>Up to how many seconds more it may take, so that those at the same distance do not all react at once.</summary>
    public float SpreadSeconds { get; init; }

    /// <summary>The delay at a distance.</summary>
    /// <param name="meters">The distance to the friend.</param>
    /// <param name="draw">Which part of <see cref="SpreadSeconds"/> it takes, from 0 to 1.</param>
    internal double SecondsAt(float meters, double draw) => Math.Clamp((meters - FreeMeters) * SecondsPerMeter, 0, MostSeconds) + (draw * SpreadSeconds);

    internal string? FindFault() =>
        !(IsAmount(FreeMeters) && IsAmount(SecondsPerMeter) && IsAmount(MostSeconds) && IsAmount(SpreadSeconds)) ? "the numbers of 'newsDelay' are 0 or more, and finite"
        : SecondsPerMeter * MostSeconds == 0 && SpreadSeconds == 0 ? "'newsDelay' delays nothing without 'secondsPerMeter' and 'mostSeconds', or 'spreadSeconds'"
        : null;

    private static bool IsAmount(float number) => number >= 0 && float.IsFinite(number);
}
