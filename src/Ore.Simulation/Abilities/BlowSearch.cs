// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Goes through the effects of an ability for <see cref="Abilities.FindBlows"/>.</summary>
/// <param name="abilities">The abilities.</param>
/// <param name="plan">The ability.</param>
/// <param name="scope">The user without a target. A role that it lacks is not known.</param>
/// <param name="found">Gets the blows.</param>
internal sealed class BlowSearch(Abilities abilities, AbilityPlan plan, FactScope scope, List<AbilityBlow> found)
{
    private readonly Abilities _abilities = abilities;
    private readonly AbilityPlan _plan = plan;
    private readonly FactScope _scope = scope;
    private readonly List<AbilityBlow> _found = found;
    private readonly bool _isReaction = plan.Ability.On.Count > 0;
    private readonly HashSet<double?> _chancesOfShots = [];

    public void Run()
    {
        FindIn(_plan.Do, new AbilityBlow(default, null), isKept: _plan.IsForDeath);
        if (_chancesOfShots.Count > 0)
        {
            // Nobody can tell which of several shots strikes.
            double? chance = _chancesOfShots.Count == 1 ? _chancesOfShots.First() : null;
            FindIn(_plan.OnHit, new AbilityBlow(default, null) { By = BlowPath.Shot, Chance = chance }, isKept: true);
        }
    }

    // What is kept is done with the numbers that a shot, a chain or something else that has left its user took along.
    private void FindIn(IReadOnlyList<PlannedEffect> effects, AbilityBlow around, bool isKept)
    {
        foreach (PlannedEffect effect in effects)
        {
            double? chance = effect.GetChance(_scope);
            if (chance != 0)
            {
                Find(effect, around with { Chance = around.Chance * chance }, isKept);
            }
        }
    }

    private void Find(PlannedEffect effect, AbilityBlow blow, bool isKept)
    {
        if (effect.Effect.Strike is { } strike)
        {
            AddStrike(effect, strike, blow, isKept);
        }
        else if (effect.Effect.Harms is { } wound)
        {
            AddWound(effect, wound, blow);
        }
        else if (effect.Shooting is not null)
        {
            _chancesOfShots.Add(blow.Chance);
            FindIn(effect.Inner, blow with { By = blow.By | BlowPath.Shot }, isKept: true);
        }
        else if (effect.Area is { Definition: var area })
        {
            FindIn(effect.Inner, blow with { By = blow.By | BlowPath.Area, AtEdge = blow.AtEdge * area.AtEdge }, isKept || area.Speed is not null);
        }
        else if (effect.Chain is { } chain)
        {
            int turns = chain.CountTurns(_scope, _scope[AbilityPlan.User]);
            bool isOnce = effect.InnerReadTurn || turns == 1 || !chain.Definition.Again;
            FindInTurns(effect, turns, blow with { By = blow.By | BlowPath.Chain, Times = isOnce ? blow.Times : null });
        }
        else if (effect.Delay is { } delay)
        {
            int? times = CountTimes(effect, delay);
            if (times != 0)
            {
                FindInTurns(effect, times, blow with { By = blow.By | BlowPath.Delay, Times = effect.InnerReadTurn && times is not null ? blow.Times : blow.Times * times });
            }
        }
    }

    private void FindInTurns(PlannedEffect effect, int? count, AbilityBlow blow)
    {
        if (!effect.InnerReadTurn || count is not { } turns)
        {
            FindIn(effect.Inner, blow, isKept: true);
            return;
        }
        for (int turn = 1; turn <= turns; turn++)
        {
            _scope.Lent = ChainTurn.Of(turn);
            FindIn(effect.Inner, blow with { Turn = turn }, isKept: true);
        }
        _scope.Lent = null;
    }

    private int? CountTimes(PlannedEffect effect, PlannedDelay delay)
    {
        if (delay.Definition.Until?.Contains(AbilityPlan.Action) != true)
        {
            return Knows(delay.Definition.Times) ? delay.CountTimes(_scope) : null;
        }
        if (!delay.Numbers.All(number => Knows(number.Formula)) || _abilities.FindTimes(_scope.World, _scope[AbilityPlan.User], _plan.Ability, target: default) is not { } uses)
        {
            return null;
        }
        DelayTimes times = delay.TimesOf(_scope);
        int[] counts = [.. uses.Select(use => times.Within(use.Times.Lasts, _scope.World.TicksPerSecond).Count).Distinct()];
        return counts.Length == 1 ? counts[0] : null;
    }

    private void AddStrike(PlannedEffect effect, AbilityStrike strike, AbilityBlow blow, bool isKept)
    {
        if (strike.Harm is { } harm && !(harm.All(part => Knows(part.Least) && Knows(part.Most)) && Knows(strike.HitChance) && Knows(strike.CriticalChance) && Knows(strike.CriticalFactor)))
        {
            _found.Add(blow);
            return;
        }
        StrikeWeapons weapons = PlannedEffect.WeaponsOf(strike, isKept);
        int first = weapons == StrikeWeapons.Alternate ? _abilities.FindNextWeapon(_scope.World, _scope[AbilityPlan.User]) : 0;
        int end = weapons == StrikeWeapons.All ? SlotNames.Most : first + 1;
        // Whatever somebody does for their maker is answered by nobody, as a reaction.
        bool isReaction = _isReaction || (!isKept && PlannedEffect.SourceIn(_scope) != _scope[AbilityPlan.User]);
        if (effect.StrikesInHand && !isKept && _plan.HasBlowsOfSwings
            && _abilities.FindSwings(_scope.World, _scope[AbilityPlan.User], _plan.Ability) is { Count: > 0 } swings && swings.Any(static swing => swing.Blows.Count > 0))
        {
            AddSwings(effect, strike, blow, swings, weapons, first, isReaction);
            return;
        }
        for (int index = first; index < end && effect.ReleaseBlow(strike, _scope, index, isReaction) is { } made; index++)
        {
            _found.Add(blow with { Weapon = made.Weapon, Numbers = made.Numbers });
        }
    }

    // One for each weapon and share, with how many of them all swings have in the mean.
    private void AddSwings(PlannedEffect effect, AbilityStrike strike, AbilityBlow blow, IReadOnlyList<WeaponSwing> swings, StrikeWeapons weapons, int first, bool isReaction)
    {
        double weights = swings.Sum(static swing => swing.Weight);
        OrderedDictionary<(int Weapon, double Share), double> counts = [];
        foreach (WeaponSwing swing in swings)
        {
            int next = first;
            foreach (SwingBlow one in swing.Blows.DefaultIfEmpty(new SwingBlow()))
            {
                int index = one.Weapon is { } named ? Abilities.IndexOf(named) : next;
                int end = weapons == StrikeWeapons.All && one.Weapon is null ? SlotNames.Most : index + 1;
                for (int weapon = index; weapon < end && HasWeapon(weapon); weapon++)
                {
                    counts[(weapon, one.Share)] = counts.GetValueOrDefault((weapon, one.Share)) + (swing.Weight / weights);
                }
                if (weapons == StrikeWeapons.Alternate && HasWeapon(index))
                {
                    next = HasWeapon(index + 1) ? index + 1 : 0;
                }
            }
        }
        foreach (((int weapon, double share), double count) in counts)
        {
            if (effect.ReleaseBlow(strike, _scope, weapon, isReaction) is { } made)
            {
                _found.Add(blow with { Weapon = made.Weapon, Numbers = made.Numbers.Scale(share), PerUse = count });
            }
        }

        bool HasWeapon(int index) => _abilities.FindWeapon(_scope.World, _scope[AbilityPlan.User], index) is not null;
    }

    private void AddWound(PlannedEffect effect, AbilityWound wound, AbilityBlow blow)
    {
        float? seconds = Knows(effect.Effect.Over) ? effect.Effect.Over!.Evaluate(_scope) : null;
        if (seconds is { } known && !PlannedEffect.IsTime(known))
        {
            return;
        }
        BlowNumbers? numbers = null;
        if (Knows(wound.Amount))
        {
            DefinitionId kind = wound.Kind ?? default;
            double sum = _abilities.Options.Life.GetDealt(_scope.World, PlannedEffect.SourceIn(_scope), kind, Math.Max(0, wound.Amount.Evaluate(_scope)));
            numbers = new BlowNumbers([new HarmRange(kind, sum, sum)]) { CanBeCritical = false };
        }
        _found.Add(blow with { Numbers = numbers, IsOverTime = true, Seconds = seconds, IsToUser = effect.Effect.To == AbilityPlan.User });
    }

    private bool Knows(Formula? formula) => formula is null || _abilities.RolesIn(formula).All(_scope.Has);
}
