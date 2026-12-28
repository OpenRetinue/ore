// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

internal sealed class AbsorbsRule(FactNames names, Life life, TellOperation<ShieldBroken> tellBroken)
    : Rule<Absorbs, AbsorbsState>, IReplace<HarmOutcome>, IReactTo<Attached>, IReactTo<Renewed>, IReactTo<OutcomeReplaced<HarmOutcome>>
{
    public const string Name = "ore:absorbs";

    private readonly FactNames _names = names;
    private readonly Life _life = life;
    private readonly TellOperation<ShieldBroken> _tellBroken = tellBroken;

    public ReplaceStage Stage => ReplaceStage.Absorb;

    protected internal override string? FindFault(Absorbs parameters) =>
        !(parameters.Share is > 0 and <= 1) ? "'share' is above 0 and at most 1"
            : !CombatRules.ReadsOnlyOwnerAndSource(_names, parameters.Amount)
                ? "its amount reads only whoever has it, without a role, and the '" + CombatRules.Source + "'"
            : null;

    protected internal override Refusal? Check(Absorbs parameters, EntityId owner, WorldView world) =>
        world.Has(owner, _life) || world.IsItem(owner) ? null : Refusal.Mistake("only somebody with life has a shield");

    public void React(RuleContext rule, in Attached happened) => Measure(rule);

    public void React(RuleContext rule, in Renewed happened) => Measure(rule);

    [NoAllocation]
    public HarmOutcome Replace(RuleAnswer rule, in HarmOutcome outcome, Role role)
    {
        AbsorbsState state = State(rule);
        Absorbs absorbs = Parameters(rule);
        double harm = !role.IsTarget ? 0 : absorbs.Kind is { } only ? outcome.GetLeft(only, _life.Kinds) : outcome.Left;
        double taken = Math.Min(harm * absorbs.Share, state.Left);
        if (!(taken > 0))
        {
            return outcome;
        }
        SetStateIfApplied(rule, state with { Left = state.Left - taken });
        return absorbs.Kind is { } kind ? outcome.Absorb(kind, taken, _life.Kinds) : outcome.Absorb(taken);
    }

    [NoAllocation]
    public void React(RuleContext rule, in OutcomeReplaced<HarmOutcome> happened)
    {
        if (State(rule).Left <= 0)
        {
            rule.Request(_tellBroken, new ShieldBroken(rule.Wearer, rule.Source, rule.Id)).MayBeRefused();
            rule.End();
        }
    }

    // Once for each shield.
    [IgnoreAllocation]
    private void Measure(RuleContext rule)
    {
        FactScope scope = FactScope.Rent(_names, rule.World, FactNames.Owner, rule.Wearer, CombatRules.Source, rule.Source);
        (scope.MayLack, scope.Rule) = (CombatRules.Source, rule.Id);
        double amount;
        try
        {
            amount = Parameters(rule).Amount.Evaluate(scope);
        }
        finally
        {
            scope.Return();
        }
        if (!double.IsFinite(amount))
        {
            rule.ReportError($"'{Parameters(rule).Amount}' is {amount}, so this shield takes nothing.");
            amount = 0;
        }
        SetState(rule, new(Math.Max(0, amount), Math.Max(0, amount)));
        if (amount <= 0)
        {
            rule.End();
        }
    }
}
