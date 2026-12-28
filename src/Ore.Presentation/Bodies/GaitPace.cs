// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Presentation.Bodies;

/// <summary>Which clips of a <see cref="Gait"/> to play, and how fast.</summary>
/// <param name="Slower">The index of one clip.</param>
/// <param name="Faster">The index of the clip to blend it with, or the same one.</param>
/// <param name="Share">How much of the faster one there is, from 0 to 1.</param>
/// <param name="CyclesPerSecond">How fast both go on, below 0 for in reverse. They have to be at the same part of their cycles.</param>
public readonly record struct GaitPace(int Slower, int Faster, float Share, float CyclesPerSecond);
