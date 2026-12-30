// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

internal sealed class SharesHarmRule(FactNames names, Life life) : Rule<SharesHarm>, IReplace<HarmOutcome>, IReactTo<OutcomeReplaced<HarmOutcome>>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<Renewed>, IReactToWatched<Removed>
{
    public const string Name = "ore:shares-harm";

    private readonly FactNames _names = names;
    private readonly Life _life = life;

    public ReplaceStage Stage => ReplaceStage.Absorb;

    protected internal override string? FindFault(SharesHarm parameters) =>
        Abilities.Abilities.TryGetConstant(parameters.Share, out float share) && !(share is > 0 and <= 1) ? "'share' is above 0 and at most 1"
            : _names.RolesIn(parameters.Share).Any(static role => role is not (FactNames.Owner or CombatRules.Source))
                ? "its share reads only whoever is harmed, without a role, and the '" + CombatRules.Source + "', who takes it"
            : null;

    [NoAllocation]
    public HarmOutcome Replace(RuleAnswer rule, in HarmOutcome outcome, Role role)
    {
        EntityId owner = outcome.Context.Target;
        EntityId helper = rule.Source;
        if (!(role.IsTarget || role.IsMember) || outcome.Context.IsPassedOn || helper == owner
            || !rule.World.Has(helper, _life) || _life.CheckThatItCanAct(rule.World, helper) is not null)
        {
            return outcome;
        }
        FactScope scope = FactScope.Rent(_names, rule.World, FactNames.Owner, owner, CombatRules.Source, helper);
        scope.Rule = rule.Id;
        try
        {
            float share = Parameters(rule).Share.Evaluate(scope);
            return share > 0 ? outcome.Absorb(Math.Min(share, 1) * outcome.Left) : outcome;
        }
        finally
        {
            scope.Return();
        }
    }

    public void React(RuleContext rule, in Attached happened) => rule.WatchSource();

    public void React(RuleContext rule, in Awoke happened) => rule.WatchSource();

    public void React(RuleContext rule, in Renewed happened) => rule.WatchSource();

    // A renewal can have given them another one.
    public void ReactToWatched(RuleContext rule, EntityId watched, in Removed happened)
    {
        if (watched == rule.Source)
        {
            rule.End();
        }
    }

    // What was taken off, and not the share worked out again: the helper may have changed since.
    [NoAllocation]
    public void React(RuleContext rule, in OutcomeReplaced<HarmOutcome> happened)
    {
        HarmList<HarmRange> passed = default;
        HarmList<HarmPart> partsBefore = happened.Before.Parts;
        HarmList<HarmPart> partsAfter = happened.After.Parts;
        ReadOnlySpan<HarmPart> before = partsBefore.AsSpan();
        ReadOnlySpan<HarmPart> after = partsAfter.AsSpan();
        for (int index = 0; index < before.Length; index++)
        {
            double taken = after[index].Absorbed - before[index].Absorbed;
            if (taken > 0)
            {
                double amount = before[index].BeforeResistance * (taken / before[index].AfterResistance);
                passed.Add(new HarmRange(before[index].Kind, amount, amount));
            }
        }
        HarmContext context = happened.Before.Context;
        Harm harm = new(rule.Source, passed) { Source = context.Source, Means = context.Means, Ability = context.Ability, IsReaction = context.IsReaction, IsPassedOn = true };
        // Whoever cannot take it any more leaves it to the owner.
        rule.Request(_life.Harm, harm).IfRefused((Life: _life, Harm: harm with { Target = context.Target }), static (rule, _, back) => rule.Request(back.Life.Harm, back.Harm).MayBeRefused());
    }
}
