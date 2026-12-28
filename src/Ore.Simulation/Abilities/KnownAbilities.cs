// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Abilities that its owner has, or whoever wears the item that has it. It also starts those that answer an event, see
/// <see cref="AbilityDefinition.On"/>. Content calls it <c>abilities:known</c>.</summary>
public sealed record KnownAbilities(IReadOnlyList<DefinitionReference<AbilityDefinition>> Abilities) : RuleParameters
{
    /// <summary>The ability with this id if it is among them, or null.</summary>
    internal AbilityDefinition? Find(DefinitionId id)
    {
        for (int index = 0; index < Abilities.Count; index++)
        {
            if (Abilities[index].Id == id)
            {
                return Abilities[index].Definition;
            }
        }
        return null;
    }
}

/// <summary>An ability that somebody has.</summary>
/// <param name="Ability">The ability.</param>
/// <param name="Giver">Who or what gives it: they themselves, or an item that they wear.</param>
public readonly record struct KnownAbility(AbilityDefinition Ability, EntityId Giver);

/// <summary>Somebody may use one of their abilities now, since something has happened.</summary>
internal readonly record struct MayReact(EntityId User, EntityId Rule, DefinitionId Ability, EntityId Other, AnsweredHarm? Harm, WhereStruck? Struck);

internal sealed class KnownAbilitiesRule(Abilities abilities) : Rule<KnownAbilities>, IReactTo<Struck>, IReactTo<Harmed>, IReactTo<MayReact>, IReactTo<Died>,
    IReactInRole<Struck, AsSource>, IReactInRole<Harmed, AsSource>, IReactTo<BlowAvoided>, IReactInRole<BlowAvoided, AsSource>, IContribute<AnswersAvoided>,
    IReactTo<AmountEmptied>, IReactTo<AmountFilled>
{
    private readonly Abilities _abilities = abilities;

    protected internal override bool Hears(Type happened) =>
        happened == typeof(AmountEmptied) ? _abilities.IsAnswered(AbilityEventNames.Emptied)
            : happened != typeof(AmountFilled) || _abilities.IsAnswered(AbilityEventNames.Filled);

    public void React(RuleContext rule, in Struck happened) => Suffer(rule, happened.Outcome, isBlow: true);

    public void React(RuleContext rule, in Harmed happened) => Suffer(rule, happened.Outcome, isBlow: false);

    public void ReactInRole(RuleContext rule, in Struck happened, AsSource role) => Do(rule, happened.Outcome, isBlow: true);

    public void ReactInRole(RuleContext rule, in Harmed happened, AsSource role) => Do(rule, happened.Outcome, isBlow: false);

    public void React(RuleContext rule, in BlowAvoided happened) =>
        React(rule, happened.Outcome, happened.Outcome.Context.Source, AbilityEventNames.Struck, second: null, isSource: false);

    public void ReactInRole(RuleContext rule, in BlowAvoided happened, AsSource role) =>
        React(rule, happened.Outcome, happened.Outcome.Context.Target, AbilityEventNames.Strikes, second: null, isSource: true);

    public void Contribute(RuleAnswer rule, in AnswersAvoided question, Role role, Contributions contributions)
    {
        if (!role.IsTarget && !role.IsSource)
        {
            return;
        }
        IReadOnlyList<DefinitionReference<AbilityDefinition>> abilities = Parameters(rule).Abilities;
        for (int index = 0; index < abilities.Count; index++)
        {
            AbilityDefinition ability = abilities[index].Definition;
            if (((role.IsTarget && IsOn(ability, AbilityEventNames.Struck)) || (role.IsSource && IsOn(ability, AbilityEventNames.Strikes)))
                && AbilityHits.Answers(ability.Hits, question, rule.World))
            {
                contributions.Add(1);
                return;
            }
        }
    }

    public void React(RuleContext rule, in MayReact happened)
    {
        if (happened.Rule == rule.Id && Parameters(rule).Find(happened.Ability) is { } ability)
        {
            _abilities.Reactions.React(rule, rule.Wearer, ability, happened.Other, happened.Harm, happened.Struck);
        }
    }

    public void React(RuleContext rule, in Died happened)
    {
        IReadOnlyList<DefinitionReference<AbilityDefinition>> abilities = Parameters(rule).Abilities;
        for (int index = 0; index < abilities.Count; index++)
        {
            AbilityDefinition ability = abilities[index].Definition;
            if (ability.On.Contains(AbilityEventNames.Dies) && Simulation.Abilities.Abilities.FindWhoGives(rule.World, rule.Wearer, ability).Rule == rule.Id)
            {
                _abilities.Reactions.ReactToDeath(rule, rule.Wearer, ability, happened.Source);
            }
        }
    }

    public void React(RuleContext rule, in AmountEmptied happened) => React(rule, happened.Amount, happened.Source, AbilityEventNames.Emptied);

    public void React(RuleContext rule, in AmountFilled happened) => React(rule, happened.Amount, happened.Source, AbilityEventNames.Filled);

    private void React(RuleContext rule, Amount amount, EntityId source, string name)
    {
        IReadOnlyList<DefinitionReference<AbilityDefinition>> abilities = Parameters(rule).Abilities;
        for (int index = 0; index < abilities.Count; index++)
        {
            AbilityDefinition ability = abilities[index].Definition;
            if (IsOn(ability, name) && _abilities.Amounts[ability.Of!] == amount && Simulation.Abilities.Abilities.FindWhoGives(rule.World, rule.Wearer, ability).Rule == rule.Id)
            {
                LetReact(rule, ability, source, harm: null);
            }
        }
    }

    // Each in a call of its own, since it has to see what the one before has paid and begun.
    private void LetReact(RuleContext rule, AbilityDefinition ability, EntityId other, AnsweredHarm? harm) =>
        rule.Request(_abilities.TellMayReact, new MayReact(rule.Wearer, rule.Id, ability.Id, other, harm, _abilities.Reactions.FindWhereStruck(rule.World, rule.Wearer, ability, other)))
            .MayBeRefused();

    private void Suffer(RuleContext rule, in HarmOutcome harm, bool isBlow) => React(
        rule, harm, harm.Context.Source, isBlow ? AbilityEventNames.Struck : null, harm.LifeLost > 0 ? AbilityEventNames.Harmed : null, isSource: false);

    private void Do(RuleContext rule, in HarmOutcome harm, bool isBlow) => React(
        rule, harm, harm.Context.Target, isBlow ? AbilityEventNames.Strikes : null, harm.Change.Dies ? AbilityEventNames.Kills : null, isSource: true);

    private void React(RuleContext rule, in HarmOutcome harm, EntityId other, string? first, string? second, bool isSource)
    {
        // Or two who answer each other would never end. Nobody has attacked whoever takes harm for another.
        if (harm.Context.IsReaction || (harm.Context.IsPassedOn && !isSource))
        {
            return;
        }
        IReadOnlyList<DefinitionReference<AbilityDefinition>> abilities = Parameters(rule).Abilities;
        for (int index = 0; index < abilities.Count; index++)
        {
            AbilityDefinition ability = abilities[index].Definition;
            // A shot that hits does what it carries.
            if (((IsOn(ability, first) && AbilityHits.Fit(ability.Hits, harm, rule.World)) || IsOn(ability, second))
                && !(isSource && first is not null && !harm.Context.IsInHand && AbilityReactions.IsCarriedBy(rule.World, harm.Context.Means, rule.Wearer, ability))
                && Simulation.Abilities.Abilities.FindWhoGives(rule.World, rule.Wearer, ability).Rule == rule.Id)
            {
                LetReact(rule, ability, other, AnsweredHarm.For(_abilities.PlanOf(ability), harm));
            }
        }
    }

    private static bool IsOn(AbilityDefinition ability, string? name)
    {
        for (int index = 0; index < ability.On.Count; index++)
        {
            if (ability.On[index] == name)
            {
                return true;
            }
        }
        return false;
    }
}
