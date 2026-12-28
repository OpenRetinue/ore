// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>On a shot: a reaction of its user to a hit, with the numbers of the moment in which it left.</summary>
/// <param name="Kept">The ability with its numbers from when the shot left.</param>
/// <param name="Chance">How likely it is, or null if that depends on the harm.</param>
internal sealed record ShotReaction(AbilityShot Kept, double? Chance) : RuleParameters;

internal sealed class ShotReactionRule(Abilities abilities) : Rule<ShotReaction>, IReactInRole<Struck, AsMeans>, IReactInRole<BlowAvoided, AsMeans>, IContribute<AnswersAvoided>
{
    private readonly Abilities _abilities = abilities;

    public void Contribute(RuleAnswer rule, in AnswersAvoided question, Role role, Contributions contributions)
    {
        if (role.IsMeans && IsOfShooter(rule.World, rule.Owner, Parameters(rule)) && AbilityHits.Answers(Parameters(rule).Kept.Ability.Definition.Hits, question, rule.World))
        {
            contributions.Add(1);
        }
    }

    public void ReactInRole(RuleContext rule, in Struck happened, AsMeans role) => React(rule, happened.Outcome);

    public void ReactInRole(RuleContext rule, in BlowAvoided happened, AsMeans role) => React(rule, happened.Outcome);

    // On an area or a chain that a shot has left there is no shooter, and only what is theirs has come along.
    private static bool IsOfShooter(WorldView world, EntityId shot, ShotReaction reaction) =>
        !world.TryGetProjectile(shot, out Projectile projectile) || projectile.Shooter == reaction.Kept.User;

    private void React(RuleContext rule, in HarmOutcome harm)
    {
        ShotReaction reaction = Parameters(rule);
        AbilityDefinition ability = reaction.Kept.Ability.Definition;
        if (harm.Context.IsReaction || harm.Context.Means != rule.Owner || !IsOfShooter(rule.World, rule.Owner, reaction) || !AbilityHits.Fit(ability.Hits, harm, rule.World))
        {
            return;
        }
        WhereStruck? struck = null;
        if (_abilities.Reactions.CheckCarried(rule.World, reaction.Kept.User, ability, harm.Context.Target) is not null)
        {
            struck = _abilities.Reactions.FindWhereStruck(rule.World, reaction.Kept.User, ability, harm.Context.Target);
            if (struck is null)
            {
                return;
            }
        }
        AnsweredHarm? answered = AnsweredHarm.For(_abilities.PlanOf(ability), harm);
        double chance = reaction.Chance ?? _abilities.GetChance(rule.World, reaction.Kept.User, ability, answered);
        if (!(chance >= 1) && !rule.Random.Chance(chance))
        {
            return;
        }
        AbilityTarget target = struck is { } place ? new(new NavigationPlace(place.Bottom)) : new(harm.Context.Target);
        rule.Request(_abilities.TakeEffect, new TakeEffect(reaction.Kept.User, ability, target, Pays: false, HasEffect: true, IsReaction: true) { IsCarried = true, Struck = struck })
            .Then((_abilities, reaction.Kept, target.Who, Harm: answered, Struck: struck), static (rule, _, hit) => hit._abilities.Reactions.HaveCarriedEffect(rule, hit.Kept, hit.Who, hit.Harm, hit.Struck))
            .MayBeRefused();
    }
}
