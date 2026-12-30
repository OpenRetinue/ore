// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <content>Reads amounts, what adds to them and what shields them.</content>
public sealed partial class WorldView
{
    /// <summary>Works out a value from what the rules contribute now. Nothing is used up for it.</summary>
    /// <exception cref="InvalidOperationException">It depends on something that the rule has asked to change in this call, or
    /// on itself.</exception>
    public double Get<TQuestion>(Value<TQuestion> value, in TQuestion question)
        where TQuestion : struct
    {
        AnnounceRead();
        return _runner.Questions.Get(value, question);
    }

    /// <summary>Lists what rules contribute to a value, such as for a screen that shows why a strength is 17. It works the value out anew, so it is not
    /// meant for every step. Nothing is used up for it.</summary>
    /// <param name="value">The value.</param>
    /// <param name="question">What is asked.</param>
    /// <param name="found">Gets the contributions in place of what it has, in the order in which they count: by <see cref="Contribution.Stage"/>, and those of
    /// one stage in the order in which their rules were attached.</param>
    /// <inheritdoc cref="Get{TQuestion}(Value{TQuestion}, in TQuestion)" path="/exception"/>
    public Explanation Explain<TQuestion>(Value<TQuestion> value, in TQuestion question, List<Contribution> found)
        where TQuestion : struct
    {
        ArgumentNullException.ThrowIfNull(found);
        return _runner.Questions.Explain(value, question, found);
    }

    /// <summary>Asks something as if items had moved or somebody had other values, stood elsewhere or had less left, such as for a screen that shows what a ring or two points in strength
    /// would change. Nothing changes.</summary>
    /// <param name="what">What is taken as given. It comes on top of what is already, if one such question asks another.</param>
    /// <param name="ask">Asks it, also several things at once, from the view that it gets.</param>
    /// <exception cref="ArgumentException">An item is elsewhere, two would be in one slot, a pile has no room, a value is not finite, there is no such
    /// attribute or set, or somebody has no such amount or stands nowhere.</exception>
    public T AsIf<T>(AsIf what, Func<WorldView, T> ask)
    {
        ArgumentNullException.ThrowIfNull(what);
        ArgumentNullException.ThrowIfNull(ask);
        return _runner.AskAsIf(what, ask, static (world, ask) => ask(world));
    }

    /// <summary>Asks something as if items had moved or somebody had other values, as <see cref="AsIf{T}(Rules.AsIf, Func{WorldView, T})"/> does, for a
    /// question that needs something from outside.</summary>
    /// <param name="what">What is taken as given.</param>
    /// <param name="state">Is handed to the question, which then needs no closure.</param>
    /// <param name="ask">Asks it.</param>
    public T AsIf<TState, T>(AsIf what, TState state, Func<WorldView, TState, T> ask)
        where TState : allows ref struct
    {
        ArgumentNullException.ThrowIfNull(what);
        ArgumentNullException.ThrowIfNull(ask);
        return _runner.AskAsIf(what, state, ask);
    }

    internal int? FindGivenRanks(EntityId who, DefinitionId name) => _runner.FindGivenRanks(who, name);

    internal bool TryGetGiven(EntityId who, DefinitionId name, out double value) => _runner.TryGetGiven(who, name, out value);

    /// <summary>An amount of an entity, at most its maximum.</summary>
    /// <exception cref="InvalidOperationException">The entity does not have the amount, or the rule has asked to change it in
    /// this call.</exception>
    public double Get(EntityId entity, Amount amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        double stored = _runner.TryGetGivenAmount(entity, amount, out double given) ? given : Get(entity, amount.State);
        return Math.Min(stored, amount.GetMaximum(this, entity));
    }

    /// <summary>The most that an entity can have of an amount. For somebody dead or away it is what they can have once their rules
    /// wake.</summary>
    public double GetMaximum(EntityId entity, Amount amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        return amount.GetMaximum(this, entity);
    }

    /// <summary>How much of an amount somebody will still get from what heals or gives over time, such as a potion they have drunk, also beyond the maximum. The
    /// bonus counts that they had when each was given. What has no end counts for nothing.</summary>
    [NoAllocation]
    public double GetComing(EntityId entity, Amount amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        double coming = 0;
        using RentedList<EntityId> rules = new();
        FindRules(entity, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (GetParameters(rule) is HealOverTime && TryGetState(rule, out OverTimeState state) && state.Of == amount.State.Name)
            {
                coming += state.Arrives * (GetBeatsLeft(rule) ?? 0);
            }
        }
        return coming;
    }

    /// <summary>What the shields of somebody still take together, of <see cref="Absorbs"/> on themselves and on what they wear.</summary>
    [NoAllocation]
    public ShieldLeft GetShield(EntityId entity)
    {
        ShieldLeft sum = default;
        using RentedList<(EntityId Rule, EntityId Owner, Absorbs Absorbs)> rules = new();
        FindActing(entity, rules.List);
        foreach ((EntityId rule, _, _) in rules.List)
        {
            if (TryGetState(rule, out AbsorbsState state))
            {
                sum = new(sum.Left + state.Left, sum.Whole + state.Whole);
            }
        }
        return sum;
    }

    /// <summary>How many beats something over time has left, or null if it has no end.</summary>
    internal long? GetBeatsLeft(EntityId rule) =>
        _runner.GetTimesLeft(rule, _runner.NameOfTimer(rule, OverTimeTimer.Beat), countsEnd: GetParameters(rule) is not OverTime { BeatsAtStart: true })
            + (_runner.HasTimer(rule, _runner.NameOfTimer(rule, OverTimeTimer.First)) ? 1 : 0);

    internal bool IsTimeOver(EntityId rule) => _runner.IsTimeOver(rule);

    /// <summary>How much of what is given would arrive with what rules contribute, such as half as much again, if there were no maximum. Life is healed.</summary>
    /// <param name="entity">Who gets it.</param>
    /// <param name="amount">The amount.</param>
    /// <param name="given">How much is given.</param>
    /// <param name="source">Who gives it, or the default.</param>
    public double GetArriving(EntityId entity, Amount amount, double given, EntityId source = default)
    {
        ArgumentNullException.ThrowIfNull(amount);
        return amount is Life life ? ((HealOperation)life.Heal).Ask(this, new Heal(entity, given) { Source = source })
            : _runner.GetArriving(new ChangeAmount(entity, amount, given) { Source = source });
    }

    /// <summary>Whether an entity has an amount at all, even if that is 0.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change it in this call.</exception>
    public bool Has(EntityId entity, Amount amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        return Has(entity, amount.State);
    }

    internal HarmList<HarmRange> AddHarm(in HarmContext context, in HarmList<HarmRange> parts) =>
        _runner.Questions.AddHarm(context, parts);

    /// <summary>What <see cref="WeaponNumberBonus"/> adds to one of the <see cref="WeaponNumbers.Numbers"/> of a weapon, or 0 for the default.</summary>
    /// <param name="weapon">The weapon.</param>
    /// <param name="user">Who strikes with it.</param>
    /// <param name="number">The name of the number.</param>
    public double GetAddedToWeapon(EntityId weapon, EntityId user, string number) =>
        _runner.Questions.WeaponNumberAdders.Uses.Count == 0 || weapon == default ? 0 : Get(AddedToWeaponValue.Instance, new AddedToWeapon(weapon, user, number));

    /// <summary>Who has an amount for somebody, such as to pay for them: themselves, their group, or whoever carries them. The default if nobody does.</summary>
    public EntityId FindWhoHas(EntityId who, Amount amount)
    {
        ArgumentNullException.ThrowIfNull(amount);
        return _runner.FindWhoHas(who, amount);
    }

    internal Purse? FindPurse(EntityId item, EntityId holder) => _runner.FindPurse(item, holder);

    internal double GetRegained(EntityId who, Amount amount) => _runner.GetRegained(who, amount);

    // The rules of somebody dead or away count for what it can have, so that nobody sees another number until they wake.
    internal double WorkOutMaximum(Amount amount, EntityId entity)
    {
        EntityId outer = _runner.CountSleepingRulesOf(entity);
        try
        {
            return amount.KeepsMaximumOf(entity)
                ? Kept.GetMaximum(entity, amount, (amount, world: this, entity), static asked => asked.amount.WorkOutMaximum(asked.world, asked.entity))
                : amount.WorkOutMaximum(this, entity);
        }
        finally
        {
            _runner.CountSleepingRulesOf(outer);
        }
    }
}
