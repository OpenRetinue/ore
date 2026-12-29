// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Changes amounts, and cuts them when a maximum falls.</content>
internal sealed partial class RuleRunner
{
    // Amounts of those whose maximum may change with a rule, and the maximum before.
    private readonly List<(EntityId Entity, int Index, double Maximum)> _maxima = [];

    // Whether maxima are compared only once several rules were attached and ended together.
    private bool _holdsCuts;

    // Amounts that have changed and were not told yet.
    private readonly List<(EntityId Entity, Amount Amount, double Before, double After)> _amountChanges = [];

    // The maximum, or null if the question for it fails.
    internal double? MaximumOf(EntityId entity, Amount amount)
    {
        try
        {
            return amount.GetMaximum(View, entity);
        }
        catch (Exception error)
        {
            Report(amount.State.Name, default, error);
            return null;
        }
    }

    // Notes the maxima before a rule is attached or ends. A rule of the world can contribute to those of everyone.
    private void NoteMaxima(EntityId owner, bool mayChange)
    {
        if (!_holdsCuts)
        {
            _maxima.Clear();
        }
        if (!mayChange)
        {
            return;
        }
        for (int index = 0; index < _schema.Amounts.Count; index++)
        {
            Amount amount = _schema.Amounts[index];
            if (owner != _world)
            {
                NoteMaximum(owner, index, amount);
                if (ActingFor.TryGetValue(owner, out EntityId wearer))
                {
                    NoteMaximum(wearer, index, amount);
                }
                continue;
            }
            foreach (EntityId entity in Store.With(amount.State))
            {
                NoteMaximum(entity, index, amount);
            }
        }
        _maxima.Sort(static (left, right) =>
        {
            int order = left.Entity.Serial.CompareTo(right.Entity.Serial);
            return order != 0 ? order : left.Index.CompareTo(right.Index);
        });
    }

    // While the rules of the dead and the away sleep, the maximum is not the one that counts. It is compared when they wake.
    private void NoteMaximum(EntityId entity, int index, Amount amount)
    {
        if (Exists(entity) && ReasonsOf(entity) == SleepReasons.None && Store.Has(entity, amount.State) && !IsNoted(entity, index)
            && MaximumOf(entity, amount) is { } maximum)
        {
            _maxima.Add((entity, index, maximum));
        }
    }

    // While cuts are held, what was noted first is what counts.
    private bool IsNoted(EntityId entity, int index)
    {
        if (!_holdsCuts)
        {
            return false;
        }
        foreach ((EntityId noted, int of, _) in _maxima)
        {
            if (noted == entity && of == index)
            {
                return true;
            }
        }
        return false;
    }

    // Cuts what is above a maximum that has fallen since it was noted.
    private void CutToMaxima()
    {
        if (_holdsCuts)
        {
            return;
        }
        foreach ((EntityId entity, int index, double before) in _maxima)
        {
            // It does not have all yet that it holds.
            if (_toCut.Contains(entity))
            {
                continue;
            }
            Amount amount = _schema.Amounts[index];
            double after = MaximumOf(entity, amount) ?? before;
            double stored = Store.Get(entity, amount.State);
            if (after < before && stored > after)
            {
                Store.Set(entity, amount.State, after);
                NoteAmountChange(entity, amount, Math.Min(stored, before), after);
            }
        }
        _maxima.Clear();
    }

    // Nobody did it, so only the one concerned and the world take part.
    private void TellCuts()
    {
        if (_amountChanges.Count > 0 && !_holdsCuts)
        {
            Landing.Begin("ore:cut");
            TellAmountChanges();
        }
    }

    /// <summary>Adds to an amount within its limits, and returns the new one.</summary>
    public double ChangeAmount(EntityId entity, Amount amount, double by)
    {
        // Without a maximum that can be known, it does not rise.
        double stored = Store.Get(entity, amount.State);
        double maximum = MaximumOf(entity, amount) ?? stored;
        double before = Math.Min(stored, maximum);
        double after = Math.Clamp(before + by, 0, maximum);
        if (after != before)
        {
            Store.Set(entity, amount.State, after);
            NoteAmountChange(entity, amount, before, after);
            if (after < before)
            {
                NoteFall(entity, amount);
            }
            else
            {
                NoteRise(entity, amount, after);
            }
        }
        return after;
    }

    private void NoteAmountChange(EntityId entity, Amount amount, double before, double after)
    {
        Raise(entity, _schema.ChangeAspects.Amounts);
        for (int index = 0; index < _amountChanges.Count; index++)
        {
            if (_amountChanges[index].Entity == entity && _amountChanges[index].Amount == amount)
            {
                _amountChanges[index] = _amountChanges[index] with { After = after };
                return;
            }
        }
        _amountChanges.Add((entity, amount, before, after));
    }

    /// <summary>Tells each amount that has changed, once.</summary>
    public void TellAmountChanges()
    {
        foreach ((EntityId entity, Amount amount, double before, double after) in _amountChanges)
        {
            amount.TellChange(this, entity, before, after);
        }
        _amountChanges.Clear();
    }
}
