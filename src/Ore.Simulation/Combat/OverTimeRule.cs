// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

internal abstract class OverTimeRule<TParameters>(FactNames names, Life life)
    : Rule<TParameters, OverTimeState>, IReactTo<Attached>, IReactTo<Renewed>, IReactToTimer<OverTimeTimer>
    where TParameters : OverTime
{
    private readonly FactNames _names = names;

    protected Life Life { get; } = life;

    protected internal override float GetDuration(TParameters parameters) => parameters.Seconds ?? float.PositiveInfinity;

    protected internal override StackId? GetStack(TParameters parameters) => new(parameters.Stack ?? parameters.DefaultStack);

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<TParameters> arriving) => arriving.Parameters.Again switch
    {
        SecondDose.Adds => StackAnswer.KeepBoth,
        SecondDose.Refuses => StackAnswer.KeepPresent(DoseRefusals.HasIt),
        SecondDose.KeepsStronger when IsStronger(present, arriving) => StackAnswer.KeepPresent(DoseRefusals.HasStronger),
        _ => present.Parameters is OverTime other && arriving.Parameters.IsSame(other)
            ? StackAnswer.Renew(Math.Max(present.TimeLeft, arriving.Duration)) with { TakesSource = true }
            : StackAnswer.Replace,
    };

    protected internal override string? FindFault(TParameters parameters) =>
        FindFaultOf(parameters) is { } fault ? fault
            : !(parameters.Every > 0 && float.IsFinite(parameters.Every)) || !(parameters.Seconds is null or (> 0 and < float.PositiveInfinity)) ? "'every' and 'seconds' are above 0"
            : parameters is { Again: SecondDose.Extends or SecondDose.Joins } and not HealOverTime ? "'extends' and 'joins' are only for what heals or gives"
            : !CombatRules.ReadsOnlyOwnerAndSource(_names, parameters.Amount)
                ? "its amount reads only whoever has it, without a role, and the '" + CombatRules.Source + "'"
            : null;

    protected internal override Refusal? Check(TParameters parameters, EntityId owner, WorldView world) =>
        world.Has(owner, AmountOf(parameters)!) ? null : Refusal.Mistake("only somebody with '{Subject}' has it", subject: AmountOf(parameters));

    public void React(RuleContext rule, in Attached happened)
    {
        rule.StartTimer(OverTimeTimer.Beat, Parameters(rule).Every, repeat: true);
        if (Parameters(rule).BeatsAtStart)
        {
            // A timer, so that until then the beat counts among those that are still to come.
            rule.StartTimer(OverTimeTimer.First, 0);
        }
        Measure(rule);
    }

    public void React(RuleContext rule, in Renewed happened) => Measure(rule);

    public void ReactToTimer(RuleContext rule, OverTimeTimer timer, int times)
    {
        if (timer == OverTimeTimer.Beat && Parameters(rule).BeatsAtStart && rule.World.IsTimeOver(rule.Id))
        {
            times--;
        }
        double amount = State(rule).Amount * times;
        if (amount > 0)
        {
            Change(rule, amount);
        }
    }

    protected abstract void Change(RuleContext rule, double amount);

    /// <summary>The amount that it changes, or null if there is none of that name.</summary>
    protected virtual Amount? AmountOf(TParameters parameters) => Life;

    protected virtual string? FindFaultOf(TParameters parameters) => null;

    protected virtual OverTimeState Begin(RuleContext rule, double amount) => new(amount);

    /// <summary>What the source makes of an amount.</summary>
    protected virtual double GetGiven(TParameters parameters, WorldView world, EntityId source, double amount) => amount;

    // Of the same kind of rule only: nobody can say whether harm is stronger than healing.
    private bool IsStronger(PresentRule present, in ArrivingRule<TParameters> arriving) =>
        present.Parameters is TParameters other && present.TryGetState(out OverTimeState state)
            && state.Amount / other.Every > WorkOut(arriving.Parameters, present.World, present.Owner, arriving.Source, rule: default) / arriving.Parameters.Every;

    protected double WorkOut(TParameters parameters, WorldView world, EntityId owner, EntityId source, EntityId rule)
    {
        FactScope scope = FactScope.Rent(_names, world, FactNames.Owner, owner, CombatRules.Source, source);
        (scope.MayLack, scope.Rule) = (CombatRules.Source, rule);
        try
        {
            return GetGiven(parameters, world, source, Math.Max(0, parameters.Amount.Evaluate(scope)));
        }
        finally
        {
            scope.Return();
        }
    }

    [IgnoreAllocation]
    private void Measure(RuleContext rule)
    {
        double amount;
        try
        {
            amount = WorkOut(Parameters(rule), rule.World, rule.Owner, rule.Source, rule.Id);
        }
        catch (Exception error)
        {
            rule.ReportFailure($"'{Parameters(rule).Amount}', the amount of a dose,", rule.Owner, error);
            amount = 0;
        }
        if (!double.IsFinite(amount))
        {
            rule.ReportError($"'{Parameters(rule).Amount}' is {amount}, so this dose does nothing.");
            amount = 0;
        }
        SetState(rule, Begin(rule, amount));
    }
}

internal enum OverTimeTimer
{
    Beat,
    First,
}

internal sealed class HarmOverTimeRule(FactNames names, Life life) : OverTimeRule<HarmOverTime>(names, life)
{
    public const string Name = "ore:harm-over-time";

    protected override double GetGiven(HarmOverTime parameters, WorldView world, EntityId source, double amount) =>
        HarmKinds.GetDealtAmount(Life.Kinds, world, source, parameters.Kind ?? default, amount);

    protected override void Change(RuleContext rule, double amount) =>
        rule.Request(Life.Harm, new Harm(rule.Owner, amount, Parameters(rule).Kind ?? default) { Source = rule.Source, Ability = rule.World.GetAbility(rule.Id) }).MayBeRefused();
}

internal sealed class HealOverTimeRule(FactNames names, Life life, Func<string, Amount?> find) : OverTimeRule<HealOverTime>(names, life)
{
    public const string Name = "ore:heal-over-time";

    // So that a time of three beats, written with single precision, has three.
    private const double LeastBeat = 1e-4;

    private readonly Func<string, Amount?> _find = find;

    protected override Amount? AmountOf(HealOverTime parameters) => parameters.What is { } what ? _find(what) : Life;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<HealOverTime> arriving)
    {
        HealOverTime dose = arriving.Parameters;
        if (dose.Again is not (SecondDose.Extends or SecondDose.Joins))
        {
            return base.Meet(present, arriving);
        }
        if (present.Parameters is not HealOverTime other || other.What != dose.What)
        {
            return StackAnswer.Replace;
        }
        double each = WorkOut(dose, present.World, present.Owner, arriving.Source, rule: default);
        if (dose.Seconds is not { } seconds || !(each > 0) || !present.TryGetState(out OverTimeState state) || present.World.GetBeatsLeft(present.Id) is not { } left)
        {
            return StackAnswer.KeepBoth;
        }
        // With its beats at the start, one that is cut short comes too.
        double beats = dose.BeatsAtStart ? Math.Ceiling((seconds / dose.Every) - LeastBeat) : Math.Floor((seconds / dose.Every) + LeastBeat);
        (double Seconds, float Every) alone = dose.Alone ?? (beats * dose.Every, dose.Every);
        double sum = (each * beats) + (state.Amount * left);
        if (dose.Again == SecondDose.Joins)
        {
            return StackAnswer.ReplaceWith(Join(dose, alone, sum, sum / each * dose.Every));
        }
        // Those that it takes in run side by side, so the longest counts. The beat begins anew, so each counts with whole beats.
        double longest = Math.Max((beats * dose.Every) - alone.Seconds, left * (double)other.Every);
        return StackAnswer.ReplaceWith(Join(dose, alone, sum, alone.Seconds + longest));
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static HealOverTime Join(HealOverTime dose, (double Seconds, float Every) alone, double sum, double seconds)
    {
        int beats = (int)Math.Clamp(Math.Floor((seconds / alone.Every) + LeastBeat), 1, int.MaxValue);
        float every = (float)(seconds / beats);
        return dose with { Amount = Formula.FromNumber((float)(sum / beats)), Every = every, Seconds = dose.BeatsAtStart ? MathF.BitDecrement(every * beats) : MathF.BitIncrement(every * beats), Alone = alone };
    }

    // Text only for a fault in what content asks for.
    [IgnoreAllocation]
    protected override string? FindFaultOf(HealOverTime parameters) => AmountOf(parameters) is null ? $"there is no amount '{parameters.What}'" : null;

    protected override OverTimeState Begin(RuleContext rule, double amount)
    {
        Amount what = AmountOf(Parameters(rule))!;
        return new(amount, rule.World.GetArriving(rule.Owner, what, amount, rule.Source), what.State.Name);
    }

    protected override void Change(RuleContext rule, double amount)
    {
        if (AmountOf(Parameters(rule)) is { } what and not Actors.Life)
        {
            rule.ChangeAmount(new(rule.Owner, what, amount) { Source = rule.Source }).MayBeRefused();
        }
        else
        {
            rule.Request(Life.Heal, new Heal(rule.Owner, amount) { Source = rule.Source, Ability = rule.World.GetAbility(rule.Id) }).MayBeRefused();
        }
    }
}
