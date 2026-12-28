// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Growth;

/// <summary>How far somebody is in an attribute that grows, such as for a bar.</summary>
/// <param name="Level">The own level, without what rules contribute.</param>
/// <param name="Experience">The whole experience.</param>
/// <param name="AtLevel">What the level has taken.</param>
/// <param name="AtNext">What the next level takes, or null at the last one.</param>
public readonly record struct LevelProgress(int Level, double Experience, double AtLevel, double? AtNext)
{
    /// <summary>The part of the way to the next level, from 0 to 1. At the last level it is 1.</summary>
    public double Part => AtNext is { } next ? (Experience - AtLevel) / (next - AtLevel) : 1;
}
