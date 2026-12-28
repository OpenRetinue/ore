// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation;

/// <summary>What a body plays at a moment.</summary>
/// <param name="Clip">The name of the clip, as the <see cref="IClipLengths"/> have it.</param>
/// <param name="Seconds">How far the clip is.</param>
/// <param name="Rate">How fast it plays, where 1 is its own speed and below 0 is in reverse.</param>
/// <param name="Repeats">Whether it begins again at its end, as a walk does.</param>
public readonly record struct ClipMoment(string Clip, float Seconds, float Rate, bool Repeats);
