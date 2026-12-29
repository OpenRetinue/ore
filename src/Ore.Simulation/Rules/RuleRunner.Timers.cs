// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Runs the timers of rules, and ends those whose time is over.</content>
internal sealed partial class RuleRunner
{
    // After the timers of the same rule.
    private const int EndOfDuration = int.MaxValue;

    // One tick, less what a float loses: 1/60 s is not exact.
    private const double ShortestRepeat = 1 - 1e-6;

    private readonly List<(EntityId Use, int Index, ulong Key)> _dueTimers = [];

    public void StartTimer(EntityId use, string name, float seconds, bool repeat, bool countsOn)
    {
        ThrowIfLastCall("a timer");
        double ticks = (double)seconds * TicksPerSecond;
        if (!float.IsFinite(seconds) || seconds < 0 || (repeat && ticks < ShortestRepeat))
        {
            throw new ArgumentOutOfRangeException(
                nameof(seconds), seconds, $"The timer '{name}' needs a time, of at least one tick when it repeats.");
        }
        ThrowIfTooLate(use, "the timer", countsOn ? SleepReasons.None : ~SleepReasons.None, name);
        RuleTimer timer = RuleTimer.Start(name, Tick, ticks, repeat, countsOn) with
        {
            StoppedAt = Store.Has(use, _schema.Asleep) ? Tick : null,
        };
        if (TryFindTimer(use, name, out ulong key))
        {
            Store.Replace(use, _schema.Timers, key, timer);
        }
        else
        {
            Store.Add(use, _schema.Timers, timer);
        }
    }

    public bool StopTimer(EntityId use, string name) =>
        TryFindTimer(use, name, out ulong key) && Store.Remove(use, _schema.Timers, key);

    /// <summary>Sets when a rule ends by itself, or that it does not.</summary>
    public void SetTimeLeft(EntityId use, float seconds)
    {
        ThrowIfLastCall("a duration");
        if (float.IsNaN(seconds))
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "A duration is a number.");
        }
        if (_runningOut.Contains(use))
        {
            throw new InvalidOperationException("The time of the rule ran out while it slept, and it ends.");
        }
        SetTimeLeft(use, seconds, countsOn: DurationCountsWhileAsleep(use));
    }

    private void SetTimeLeft(EntityId use, float seconds, bool countsOn)
    {
        if (float.IsPositiveInfinity(seconds))
        {
            Store.Clear(use, _schema.Duration);
            return;
        }
        RuleDuration duration = RuleDuration.Start(Tick, (double)seconds * TicksPerSecond);
        SleepReasons reasons = SleepReasonsOf(use);
        bool runs = reasons == SleepReasons.None || (countsOn && (reasons & OwnerIsGone) == SleepReasons.None);
        Store.Set(use, _schema.Duration, runs ? duration : duration with { StoppedAt = Tick, CountsOn = countsOn });
    }

    public float GetTimeLeft(EntityId use) =>
        Store.TryGet(use, _schema.Duration, out RuleDuration duration)
            ? (float)(duration.TicksLeft(Tick) / (double)TicksPerSecond)
            : float.PositiveInfinity;

    public string NameOfTimer<TTimer>(EntityId use, TTimer timer)
        where TTimer : struct, Enum => Store.Get(use, _schema.Rule).Declaration.NameOf(timer);

    public double? GetSecondsOfTimer(EntityId use, string name) =>
        TryFindTimer(use, name, out ulong key) && Store.TryGet(use, _schema.Timers, key, out RuleTimer timer)
            ? (double)((timer.CountsOn ? Tick : timer.StoppedAt ?? Tick) - timer.StartTick) / TicksPerSecond
            : null;

    /// <summary>How often a timer that repeats is due yet before the time of its rule is over, or null if either has no end.</summary>
    /// <param name="use">The use of the rule.</param>
    /// <param name="name">The timer.</param>
    /// <param name="countsEnd">Whether the tick counts in which the time is over.</param>
    public long? GetTimesLeft(EntityId use, string name, bool countsEnd) =>
        TryFindTimer(use, name, out ulong key) && Store.TryGet(use, _schema.Timers, key, out RuleTimer timer) && Store.TryGet(use, _schema.Duration, out RuleDuration duration)
            ? timer.TimesUntil(countsEnd ? duration.EndTick : duration.EndTick - 1)
            : null;

    public bool HasTimer(EntityId use, string name) => TryFindTimer(use, name, out _);

    /// <summary>Whether the time of a rule, or of one that it ends with, is over in this tick.</summary>
    public bool IsTimeOver(EntityId use)
    {
        do
        {
            if (Store.TryGet(use, _schema.Duration, out RuleDuration duration) && duration.TicksLeft(Tick) == 0)
            {
                return true;
            }
        }
        while (Store.TryGetTarget(use, _schema.EndsWith, out use));
        return false;
    }

    private bool TryFindTimer(EntityId use, string name, out ulong key)
    {
        foreach (ListEntry<RuleTimer> entry in Store.Entries(use, _schema.Timers))
        {
            if (entry.Value.Name == name)
            {
                key = entry.Key;
                return true;
            }
        }
        key = 0;
        return false;
    }

    // All that is due is taken before the first rule is called, so a timer that is started again waits for its tick.
    private void RunTimers()
    {
        while (Store.TryTakeDue(_schema.Timers, Tick, out EntityId use, out ulong key))
        {
            Store.TryGet(use, _schema.Timers, key, out RuleTimer timer);
            int index = Store.Get(use, _schema.Rule).Declaration.Timers!.IndexOf(timer.Name);
            _dueTimers.Add((use, index, key));
        }
        while (Store.TryTakeDue(_schema.Duration, Tick, out EntityId use))
        {
            _dueTimers.Add((use, EndOfDuration, Key: 0));
        }
        _dueTimers.Sort(static (left, right) =>
        {
            int order = left.Use.Serial.CompareTo(right.Use.Serial);
            return order != 0 ? order : left.Index.CompareTo(right.Index);
        });
        for (int due = 0; due < _dueTimers.Count; due++)
        {
            (EntityId use, int index, ulong key) = _dueTimers[due];
            if (index == EndOfDuration)
            {
                RunTimersOfStarted(use, due + 1);
                EndIfOver(use);
            }
            else
            {
                RunDueTimer(use, index, key);
            }
        }
        _dueTimers.Clear();
    }

    private void RunDueTimer(EntityId use, int index, ulong key)
    {
        if (IsAwake(use))
        {
            RunTimer(use, index, key, Tick);
            LandAll();
        }
    }

    // As its own timers, those of what ends with a rule come before its end. They come later among those that are due, where they are no longer due then.
    private void RunTimersOfStarted(EntityId by, int from)
    {
        if (Store.Sources(by, _schema.EndsWith).Count == 0)
        {
            return;
        }
        for (int due = from; due < _dueTimers.Count; due++)
        {
            (EntityId use, int index, ulong key) = _dueTimers[due];
            if (index != EndOfDuration && EndsBecauseOf(use, by))
            {
                RunDueTimer(use, index, key);
            }
        }
    }

    // Also over others, of which each ends with the one before.
    private bool EndsBecauseOf(EntityId use, EntityId by)
    {
        while (Store.TryGetTarget(use, _schema.EndsWith, out EntityId asker))
        {
            if (asker == by)
            {
                return true;
            }
            use = asker;
        }
        return false;
    }

    // It may have ended, or set another time, since it was found to be due.
    private void EndIfOver(EntityId use)
    {
        if (Exists(use)
            && (SleepReasonsOf(use) & OwnerIsGone) == SleepReasons.None
            && Store.TryGet(use, _schema.Duration, out RuleDuration duration)
            && duration.HasRunOut(Tick))
        {
            SleepReasons reasons = SleepReasonsOf(use);
            if (reasons != SleepReasons.None && (reasons & SleepReasons.NotStrongest) == SleepReasons.None)
            {
                RunOutAsleep(use, duration.EndTick);
            }
            else
            {
                Ask(new RuleRequest(RuleRequestKind.End, use, use) { Reason = EndReason.Finished });
            }
            LandAll();
        }
    }

    // Counts what fell due up to a tick, which is the present one unless the rule ran out before.
    private void RunTimer(EntityId use, int index, ulong key, long until)
    {
        // An earlier one may have stopped it or started it again.
        if (!Store.TryGet(use, _schema.Timers, key, out RuleTimer timer) || timer.NextTick > until)
        {
            return;
        }
        int times = 1;
        if (timer.IsRepeating)
        {
            Store.Replace(use, _schema.Timers, key, timer.Next(until, out times));
        }
        else
        {
            Store.Remove(use, _schema.Timers, key);
        }
        if (!_ending.Contains(use))
        {
            Make(use, new TimerCall(Store.Get(use, _schema.Rule).Declaration.Timers!, index, times), isLast: false);
        }
    }
}
