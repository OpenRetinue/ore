// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.TimeOfDay;

/// <summary>Where the hours of a day lie, in whole steps of a world. An hour begins with the first step that is not before it.</summary>
internal sealed class ClockFace
{
    private const int Hours = 24;

    private readonly IReadOnlyList<DayPart> _parts;
    private readonly long[] _partsBegin;
    private readonly long[] _moments;

    /// <param name="ticksPerSecond">How many steps make a second.</param>
    /// <param name="options">The options of the clock.</param>
    /// <param name="hours">The hours that strike, with how many wait for each.</param>
    public ClockFace(int ticksPerSecond, ClockOptions options, IEnumerable<KeyValuePair<float, int>> hours)
    {
        TicksPerSecond = ticksPerSecond;
        TicksPerDay = Math.Max(Hours, (long)Math.Round(options.MinutesPerDay * 60 * ticksPerSecond));
        _parts = options.Parts;
        _partsBegin = [.. _parts.Select(part => Find(part.From))];
        Strikes = [.. hours.OrderBy(static hour => hour.Key).Select(hour => new Strike(Find(hour.Key), hour.Key, hour.Value))];
        _moments = [.. _partsBegin.Concat(Strikes.Select(static strike => strike.At)).Append(0).Distinct().Order()];
    }

    public int TicksPerSecond { get; }

    public long TicksPerDay { get; }

    /// <summary>The hours that strike, in their order.</summary>
    public Strike[] Strikes { get; }

    /// <summary>The step of a day with which an hour begins: the first at which <see cref="Read"/> tells it or a later one.</summary>
    public long Find(float hour)
    {
        long step = Math.Min(TicksPerDay - 1, (long)Math.Ceiling((double)hour * TicksPerDay / Hours));
        // An hour such as 5.9 lies a little beside its float, which can be that of the step before.
        while (step > 0 && HourAt(step - 1) >= hour)
        {
            step--;
        }
        return step;
    }

    /// <summary>How many steps so many hours take.</summary>
    public double CountTicks(float hours) => Math.Max(1, Math.Round((double)hours * TicksPerDay / Hours));

    /// <summary>The first time after another at which it is an hour.</summary>
    public long FindNext(long after, float hour)
    {
        long at = Find(hour);
        long day = Math.DivRem(after, TicksPerDay, out long now);
        return ((at > now ? day : day + 1) * TicksPerDay) + at;
    }

    /// <summary>The first time after another at which a day or a part begins or an hour strikes.</summary>
    public long FindNextMoment(long after)
    {
        long day = Math.DivRem(after, TicksPerDay, out long now);
        for (int index = 0; index < _moments.Length; index++)
        {
            if (_moments[index] > now)
            {
                return (day * TicksPerDay) + _moments[index];
            }
        }
        return (day + 1) * TicksPerDay;
    }

    public ClockTime Read(long time)
    {
        long day = Math.DivRem(time, TicksPerDay, out long now);
        return new((int)day + 1, HourAt(now), _parts.Count == 0 ? null : _parts[FindPart(now)].Name);
    }

    // The last step of a very long day would be rounded to 24.
    private float HourAt(long step) => Math.Min((float)((double)(step * Hours) / TicksPerDay), MathF.BitDecrement(Hours));

    /// <summary>The place of the part of the day among all.</summary>
    public int GetPart(long time) => FindPart(time % TicksPerDay);

    /// <summary>The hours that were due after one time and up to another, each once and by when it was due last, up to about so many who wait for them.</summary>
    /// <param name="after">The time before.</param>
    /// <param name="until">The time now.</param>
    /// <param name="mostWaiting">At least one hour is taken, and all that begin with the same step.</param>
    /// <param name="first">The first of them in <see cref="Strikes"/>. The others follow it, and the first of all follows the last.</param>
    /// <param name="count">How many there are.</param>
    /// <returns>The time up to which all are told with these.</returns>
    public long Take(long after, long until, int mostWaiting, out int first, out int count)
    {
        (first, count) = (0, 0);
        long day = Math.DivRem(until, TicksPerDay, out long now);
        int next = 0;
        while (next < Strikes.Length && Strikes[next].At <= now)
        {
            next++;
        }
        long last = after;
        int waiting = 0;
        for (int step = 0; step < Strikes.Length; step++)
        {
            int index = (next + step) % Strikes.Length;
            Strike strike = Strikes[index];
            long due = ((strike.At > now ? day - 1 : day) * TicksPerDay) + strike.At;
            if (due <= after)
            {
                continue;
            }
            if (count > 0 && due != last && waiting + strike.Waiting > mostWaiting)
            {
                return last;
            }
            first = count == 0 ? index : first;
            count++;
            waiting += strike.Waiting;
            last = due;
        }
        return until;
    }

    private int FindPart(long now)
    {
        int part = _partsBegin.Length - 1;
        while (part >= 0 && _partsBegin[part] > now)
        {
            part--;
        }
        return part < 0 ? _partsBegin.Length - 1 : part;
    }

    /// <summary>An hour that strikes.</summary>
    /// <param name="At">The step of the day.</param>
    /// <param name="Hour">The hour as it was added.</param>
    /// <param name="Waiting">How many wait for it.</param>
    internal readonly record struct Strike(long At, float Hour, int Waiting);
}
