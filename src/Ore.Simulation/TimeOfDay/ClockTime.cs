// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.TimeOfDay;

/// <summary>A time of the world.</summary>
/// <param name="Day">The day. The first is 1.</param>
/// <param name="Hour">The hour with its fraction, from 0 to below 24.</param>
/// <param name="Part">The part of the day, or null for a game without any.</param>
public readonly record struct ClockTime(int Day, float Hour, string? Part);
