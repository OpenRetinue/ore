// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Regions;

/// <summary>How far sources reach, for <see cref="AreaInterest"/>.</summary>
/// <param name="Loaded">What is loaded. With at least the reach of <see cref="RegionOptions.Awake"/> it is there before anybody in it would wake.</param>
/// <param name="Kept">What a loaded area has to leave before it is let go, wider, so that somebody who walks along an
/// edge does not load and let go the same area again and again.</param>
/// <param name="KeptSeconds">How long a loaded area stays beyond <paramref name="Kept"/> before it is let go. Somebody who
/// turns back soon finds it still there.</param>
/// <param name="RecheckDistance">The side of the squares across the ground, in metres, from the middle of which the reach of a
/// source is worked out, again whenever it enters another. The reach is off by no more than half of it, and the same after a load.</param>
public readonly record struct InterestSettings(
    ReachShape Loaded,
    ReachShape Kept,
    double KeptSeconds,
    float RecheckDistance)
{
    internal bool AreValid =>
        Loaded.IsValid && Kept.IsValid
        && Loaded.IsWithin(Kept)
        && KeptSeconds >= 0 && double.IsFinite(KeptSeconds)
        && RecheckDistance >= 0 && float.IsFinite(RecheckDistance);
}
