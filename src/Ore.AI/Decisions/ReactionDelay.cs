// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Decisions;

/// <summary>How much later a brain reacts to what happens farther away, such as somebody noticed or a leader who fell, on top of
/// <see cref="Brain.ReactionSeconds"/>. Those near react first, and a crowd does not think all in the same step.</summary>
public sealed record ReactionDelay
{
    /// <summary>Within this distance, in metres, there is no delay.</summary>
    public float NearMeters { get; init; } = 3;

    /// <summary>The delay for each metre beyond <see cref="NearMeters"/>.</summary>
    public float SecondsPerMeter { get; init; } = 0.015f;

    /// <summary>The longest delay.</summary>
    public float MostSeconds { get; init; } = 0.25f;

    /// <summary>The delay at a distance.</summary>
    public float SecondsAt(float meters) => Math.Clamp((meters - NearMeters) * SecondsPerMeter, 0, MostSeconds);
}
