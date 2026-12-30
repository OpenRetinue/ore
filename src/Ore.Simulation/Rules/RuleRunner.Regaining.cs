// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Runtime.InteropServices;
using Ore.Simulation.Actors;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Lets amounts come back by themselves.</content>
internal sealed partial class RuleRunner
{
    private readonly Amount[] _regained;
    private readonly List<(EntityId Of, int Index, double By)> _beats = [];

    /// <summary>How much of an amount somebody gets back per second now, below 0 if it is taken.</summary>
    public double GetRegained(EntityId of, Amount amount)
    {
        if (amount.Regaining is not { } regaining || !Store.Has(of, amount.State) || !Exists(of) || View.IsAway(of) || _schema.Life?.IsDead(View, of) == true)
        {
            return 0;
        }
        double rate = View.Get(regaining.Rate, new Regain(of, amount));
        return !double.IsFinite(rate) ? throw new InvalidOperationException($"'{amount}' of {of} would come back with {rate} per second.")
            : rate < 0 && amount is Life ? 0
            : rate > 0 && IsPaused(of, regaining) ? 0
            : rate;
    }

    public void NoteFall(EntityId of, Amount amount)
    {
        if (amount.Regaining is not { } regaining)
        {
            return;
        }
        if (regaining.MayPause())
        {
            Store.Set(of, regaining.FellAt, Tick);
        }
        if (!Store.Has(of, regaining.BeatsFrom))
        {
            Store.Set(of, regaining.BeatsFrom, Tick);
        }
    }

    /// <summary>Notes that an amount has risen. Whoever is full has no beat, so that the next fall begins a new one. Where a beat is short, whoever is not full has beats of
    /// their own from then on.</summary>
    public void NoteRise(EntityId of, Amount amount, double after)
    {
        if (amount.Regaining is not { } regaining)
        {
            return;
        }
        bool hasBeats = Store.Has(of, regaining.BeatsFrom);
        if ((!hasBeats && !HasShortBeat(regaining)) || MaximumOf(of, amount) is not { } maximum)
        {
            return;
        }
        if (after >= maximum)
        {
            Store.Clear(of, regaining.BeatsFrom);
        }
        else if (!hasBeats)
        {
            Store.Set(of, regaining.BeatsFrom, Tick);
        }
    }

    private bool HasShortBeat(Regaining regaining) => regaining.GetBeatTicks(TicksPerSecond) < TicksPerSecond;

    // Whoever has lost something has their beats from then on. Others who are not full, such as somebody made with half their life, share the first
    // step of each second, or of each beat if that is longer, in which the full are looked at too, so nothing has to notice that a maximum or a rate has
    // changed. No beat goes by the number of an entity, or one more barrel would change a fight. A beat pays for itself alone, so nobody gets what they missed
    // while they were away.
    private void RegainAmounts()
    {
        for (int index = 0; index < _regained.Length; index++)
        {
            Regaining regaining = _regained[index].Regaining!;
            StateKind<long> beatsFrom = regaining.BeatsFrom;
            long beat = regaining.GetBeatTicks(TicksPerSecond);
            foreach (EntityId of in Store.With(beatsFrom))
            {
                if (Tick - Store.Get(of, beatsFrom) is > 0 and var passed && passed % beat == 0 && MayRegain(of))
                {
                    _beats.Add((of, index, (double)beat / TicksPerSecond));
                }
            }
            // To look at everybody costs too much for each short beat. It pays for the whole time since the last look, and short beats follow from the change that it makes.
            long look = Math.Max(beat, TicksPerSecond);
            if (Tick % look != 0)
            {
                continue;
            }
            foreach (EntityId of in Store.With(_regained[index].State))
            {
                if (!Store.Has(of, beatsFrom) && MayRegain(of))
                {
                    _beats.Add((of, index, (double)look / TicksPerSecond));
                }
            }
        }
        _beats.Sort(static (left, right) =>
        {
            int order = left.Of.Serial.CompareTo(right.Of.Serial);
            return order != 0 ? order : left.Index.CompareTo(right.Index);
        });
        foreach (ref (EntityId Of, int Index, double By) beat in CollectionsMarshal.AsSpan(_beats))
        {
            beat.By *= GetRateOfBeat(beat.Of, _regained[beat.Index]);
        }
        foreach ((EntityId of, int index, double by) in _beats)
        {
            if (by != 0)
            {
                AskFor(_schema.Regain, new RegainBeat(of, _regained[index], by), asker: default);
            }
        }
        _beats.Clear();
        LandAll();
    }

    // The maximum of the dead is never kept, so a field of them would cost more than all who live.
    private bool MayRegain(EntityId of) => Exists(of) && !View.IsAway(of) && ConditionOf(of) != LifeCondition.Dead;

    // Nobody looks at the dead, so what they have become full of is found as they come back.
    private void EndBeatsOfFull(EntityId of)
    {
        foreach (Amount amount in _regained)
        {
            StateKind<long> beatsFrom = amount.Regaining!.BeatsFrom;
            if (Store.Has(of, beatsFrom) && Store.Get(of, amount.State) >= MaximumOf(of, amount))
            {
                Store.Clear(of, beatsFrom);
            }
        }
    }

    // Nothing if the game cannot say how much.
    private double GetRateOfBeat(EntityId of, Amount amount)
    {
        try
        {
            double now = Store.Get(of, amount.State);
            bool isFull = now >= amount.GetMaximum(View, of);
            if (isFull)
            {
                // Such as after the maximum fell, which no rise tells.
                Store.Clear(of, amount.Regaining!.BeatsFrom);
            }
            // Life is never taken, so nobody asks for the rate of the full.
            if (isFull && amount is Life)
            {
                return 0;
            }
            double rate = GetRegained(of, amount);
            bool isEmptied = rate < 0 && now <= 0;
            if (isEmptied && HasShortBeat(amount.Regaining!))
            {
                // They rest as the full do, until it rises.
                Store.Clear(of, amount.Regaining!.BeatsFrom);
            }
            return isEmptied || (rate > 0 && isFull) ? 0 : rate;
        }
        catch (Exception error)
        {
            Report(amount.State.Name, default, error);
            return 0;
        }
    }

    // A beat at the very end of the pause would pay for a part of it.
    private bool IsPaused(EntityId of, Regaining regaining) =>
        Store.TryGet(of, regaining.FellAt, out long fell) && regaining.PauseSeconds(View, of) * TicksPerSecond is > 0 and var pause && Tick - fell <= pause;
}
