// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Simulation.Rules;

/// <summary>A running timer of a rule.</summary>
/// <param name="Name">Its name in the rule's type of timer.</param>
/// <param name="StartTick">When it was started.</param>
/// <param name="Interval">The ticks until it is due and between two times, with their fraction.</param>
/// <param name="IsRepeating">Whether it goes on after it was due.</param>
/// <param name="TimesDue">How often it was due so far.</param>
/// <param name="NextTick">When it is due next, as if nothing stopped it from now on.</param>
/// <param name="CountsOn">Whether it counts on while its rule sleeps.</param>
/// <param name="StoppedAt">When its rule fell asleep, or null while that is awake.</param>
internal readonly record struct RuleTimer(
    string Name, long StartTick, double Interval, bool IsRepeating, long TimesDue, long NextTick, bool CountsOn, long? StoppedAt)
{
    // A longer time is as good as never, and a sum with it cannot overflow.
    public const double LongestTicks = 1L << 52;

    [JsonIgnore]
    public long? DueTick => StoppedAt is null ? NextTick : null;

    public static RuleTimer Start(string name, long tick, double interval, bool isRepeating, bool countsOn) =>
        new RuleTimer(name, tick, interval, isRepeating, TimesDue: 0, NextTick: 0, countsOn, StoppedAt: null).WithNextTick(tick);

    /// <inheritdoc cref="RuleDuration.Shift"/>
    public RuleTimer Shift(long ticks) => this with { StartTick = StartTick + ticks, NextTick = NextTick + ticks, StoppedAt = StoppedAt + ticks };

    /// <summary>The timer after its rule woke. It goes on with the time that was left, unless it counted on.</summary>
    public RuleTimer Resume(long tick)
    {
        long slept = CountsOn ? 0 : tick - (StoppedAt ?? tick);
        return this with { StartTick = StartTick + slept, NextTick = NextTick + slept, StoppedAt = null };
    }

    /// <summary>The timer after it was due at a tick, and how often it was due then.</summary>
    public RuleTimer Next(long tick, out int times)
    {
        // A time counts when it rounds to this tick or an earlier one.
        double elapsed = tick - StartTick + 0.5;
        double total = Math.Ceiling(elapsed / Interval) - 1;
        times = (int)Math.Clamp(total - TimesDue, 1, int.MaxValue);
        return (this with { TimesDue = TimesDue + times }).WithNextTick(tick);
    }

    /// <summary>How often it is due yet, up to a tick.</summary>
    public long TimesUntil(long tick) => Math.Max(0, (long)Math.Ceiling((tick - StartTick + 0.5) / Interval) - 1 - TimesDue);

    // Counted from the start, so that rounding does not add up.
    private RuleTimer WithNextTick(long tick)
    {
        double ticks = Math.Round((TimesDue + 1) * Interval, MidpointRounding.AwayFromZero);
        return this with { NextTick = Math.Max(tick + 1, StartTick + (long)Math.Min(ticks, LongestTicks)) };
    }
}
