// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Simulation.TimeOfDay;

/// <summary>What a clock keeps, from which everything else follows. Every time is a whole number of steps, counted from the beginning of the first day.</summary>
/// <param name="Since">The step at which it was last turned, started or stopped.</param>
/// <param name="Time">The time at that step.</param>
/// <param name="Runs">Whether it has run since.</param>
/// <param name="Struck">The time up to which everything that was due has been told.</param>
internal readonly record struct ClockState(long Since, long Time, bool Runs, long Struck)
{
    public long At(long tick) => Runs ? Time + (tick - Since) : Time;
}

[JsonSerializable(typeof(ClockState))]
internal sealed partial class ClockForms : JsonSerializerContext;
