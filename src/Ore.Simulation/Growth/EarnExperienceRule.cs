// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Growth;

internal sealed class EarnExperienceRule(Earning earning)
    : Rule<EarnExperience>, IReactInRole<Struck, AsPlace>, IReactInRole<Harmed, AsPlace>, IReactInRole<Healed, AsPlace>, IReactInRole<Died, AsPlace>
{
    private static readonly Refusal LetsEarn = new("the world lets others earn experience already") { Kind = new("ore:same-as-present") };

    private readonly Earning _earning = earning;

    protected internal override Lifetime? GetLifetime(EarnExperience parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(EarnExperience parameters) => new("growth:earn");

    protected internal override Refusal? Check(EarnExperience parameters, EntityId owner, WorldView world) =>
        owner == world.Entity ? null : Refusal.Mistake("only the world lets others earn experience");

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<EarnExperience> arriving) =>
        StackAnswer.KeepPresent(LetsEarn);

    public void ReactInRole(RuleContext rule, in Struck happened, AsPlace role) => CreditHarm(rule, happened.Outcome);

    public void ReactInRole(RuleContext rule, in Harmed happened, AsPlace role) => CreditHarm(rule, happened.Outcome);

    public void ReactInRole(RuleContext rule, in Healed happened, AsPlace role)
    {
        HealOutcome outcome = happened.Outcome;
        if (outcome.LifeGained <= 0)
        {
            return;
        }
        Heal heal = outcome.Heal;
        (EntityId healer, AttributeDefinition? trains) = _earning.FindDoer(rule.World, heal.Source, heal.Ability, heal.Means);
        TrainAfter(rule.Request(_earning.CreditHealing, new(heal.Target, outcome.LifeGained)), healer, trains, heal.Target);
    }

    public void ReactInRole(RuleContext rule, in Died happened, AsPlace role)
    {
        EntityId victim = happened.Who;
        if (_earning.WorthOf(rule.World, victim) > 0)
        {
            (EntityId killer, _) = _earning.FindDoer(rule.World, happened.Source, default, default);
            ShareAfter(rule.Request(_earning.CreditKill, new(victim, _earning.FindSide(rule.World, killer))).MayBeRefused(), victim);
        }
    }

    private void CreditHarm(RuleContext rule, in HarmOutcome outcome)
    {
        HarmContext harm = outcome.Context;
        if (outcome.LifeLost <= 0 || (_earning.WorthOf(rule.World, harm.Target) == 0 && _earning.WorthOf(rule.World, harm.Source) == 0))
        {
            return;
        }
        (EntityId doer, AttributeDefinition? trains) = _earning.FindDoer(rule.World, harm.Source, harm.Ability, harm.Means);
        // Own harm trains nothing, or it could be repeated without end.
        bool isOwn = doer == harm.Target;
        EntityId learner = !isOwn && _earning.CanGain(rule.World, doer) ? doer : default;
        EntityId source = !isOwn && rule.World.Exists(harm.Source) ? harm.Source : default;
        TrainAfter(rule.Request(_earning.CreditHarm, new(harm.Target, source, learner, _earning.FindSide(rule.World, doer), outcome.LifeLost)), learner, trains, harm);
    }

    private void TrainAfter(Request<HealingCredit> request, EntityId healer, AttributeDefinition? trains, EntityId target) =>
        request.Then(
            (Earning: _earning, Healer: healer, Trains: trains, Target: target),
            static (rule, credit, state) => state.Earning.Train(rule, state.Healer, state.Trains, credit.Worth, state.Target));

    private void ShareAfter(Request<KillCredit> request, EntityId victim) =>
        request.Then((Earning: _earning, Victim: victim), static (rule, kill, state) => state.Earning.ShareKill(rule, state.Victim, kill));

    private void TrainAfter(Request<HarmCredit> request, EntityId learner, AttributeDefinition? trains, HarmContext harm) =>
        request.Then(
            (Earning: _earning, Learner: learner, Trains: trains, Target: harm.Target, Source: harm.Source),
            static (rule, credit, state) =>
            {
                state.Earning.Train(rule, state.Learner, state.Trains, credit.ForLearner, state.Target);
                if (credit.ForVictim > 0)
                {
                    state.Earning.TrainArmour(rule, state.Target, credit.ForVictim, state.Source);
                }
            });
}
