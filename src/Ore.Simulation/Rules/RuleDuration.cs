// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Simulation.Rules;

/// <summary>When a rule ends that does not last for ever.</summary>
/// <param name="EndTick">When it ends, as if nothing stopped the time from now on.</param>
/// <param name="StoppedAt">When the rule fell asleep, or null while it is awake.</param>
/// <param name="CountsOn">Whether the time runs on while the rule sleeps. Then it ends when it wakes.</param>
internal readonly record struct RuleDuration(long EndTick, long? StoppedAt, bool CountsOn)
{
    [JsonIgnore]
    public long? DueTick => StoppedAt is null ? EndTick : null;

    /// <summary>Rounds as a timer does, so that a last pulse and the end come on the same tick.</summary>
    public static RuleDuration Start(long tick, double ticks) =>
        new(tick + (long)Math.Clamp(Math.Round(ticks, MidpointRounding.AwayFromZero), 1, RuleTimer.LongestTicks), null, false);

    public bool HasRunOut(long tick) => EndTick <= tick && (StoppedAt is null || CountsOn);

    public long TicksLeft(long tick) => Math.Max(0, EndTick - (CountsOn ? tick : StoppedAt ?? tick));

    /// <summary>The same as if its clock had begun at another tick, for a record, whose times count from when it was taken.</summary>
    public RuleDuration Shift(long ticks) => this with { EndTick = EndTick + ticks, StoppedAt = StoppedAt + ticks };

    public RuleDuration Resume(long tick) => new(CountsOn ? EndTick : EndTick + tick - (StoppedAt ?? tick), null, false);
}
