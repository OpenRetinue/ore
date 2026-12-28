// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Statuses;

/// <summary>Gives its owner a status. Content attaches it as <c>{ "rule": "statuses:active", "status": "venom" }</c>.</summary>
/// <param name="Status">The status.</param>
public sealed record ActiveStatus(DefinitionReference<StatusDefinition> Status) : RuleParameters;

/// <param name="Values">The numbers of <see cref="StatusDefinition.Values"/>, in their order, or null before it has begun.</param>
/// <param name="Strength">How strong it is against another of its kind.</param>
/// <param name="Seconds">Its whole time, or null for one without an end.</param>
/// <param name="IsRenewed">Whether it has new numbers that nobody was told of yet.</param>
/// <param name="HasGiven">Whether all that it gives has arrived or was refused.</param>
internal readonly record struct ActiveStatusState(ImmutableArray<double>? Values, double Strength, float? Seconds, bool IsRenewed, bool HasGiven)
{
    // An array equals only itself, and one from a save is another one with the same numbers.
    public bool Equals(ActiveStatusState other) =>
        Strength == other.Strength && Seconds == other.Seconds && IsRenewed == other.IsRenewed && HasGiven == other.HasGiven && Values.HasValue == other.Values.HasValue
            && (Values is not { } values || values.AsSpan().SequenceEqual(other.Values!.Value.AsSpan()));

    public override int GetHashCode() => HashCode.Combine(Values?.Length, Strength, Seconds, IsRenewed, HasGiven);
}

[JsonSerializable(typeof(ActiveStatusState))]
internal sealed partial class StatusForms : JsonSerializerContext;

internal sealed class ActiveStatusRule(GameStatuses statuses, FactNames names)
    : Rule<ActiveStatus, ActiveStatusState>, IReactTo<Attached>, IReactTo<Renewed>, IReactTo<EndStatus>, IReactTo<StartedRuleEnded>, IReactTo<Ended>
{
    public const string Name = "statuses:active";

    // The doses of a status meet no others, since the status itself says what a second one does.
    private const string DoseStack = "statuses:dose";

    private const float LeastSeconds = 1e-3f;

    // By the dose of the definition, since content that is loaded anew brings others.
    private static readonly ConditionalWeakTable<OverTime, OverTime> Doses = [];
    private static readonly ConditionalWeakTable<OverTime, OverTime>.CreateValueCallback MakeDose = static dose => dose with { Stack = DoseStack, Again = SecondDose.Adds };

    private readonly GameStatuses _statuses = statuses;
    private readonly FactNames _names = names;

    protected internal override StackId? GetStack(ActiveStatus parameters) => _statuses.StackOf(parameters.Status.Definition);

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<ActiveStatus> arriving)
    {
        StatusDefinition status = arriving.Parameters.Status.Definition;
        present.TryGetState(out ActiveStatusState state);
        switch (status.Again)
        {
            case SecondStatus.Adds:
                return StackAnswer.KeepBoth;
            case SecondStatus.Refuses:
                return StackAnswer.KeepPresent(DoseRefusals.HasIt);
            case SecondStatus.RestartsTime:
                return StackAnswer.Renew(state.Values is null ? present.TimeLeft : state.Seconds ?? float.PositiveInfinity);
        }
        bool isSame = ((ActiveStatus)present.Parameters).Status.Id == status.Id;
        if (!isSame && status.Again == SecondStatus.Renews)
        {
            return StackAnswer.Replace;
        }
        ActiveStatusState numbers = WorkOut(status, present.World, present.World.GetOwner(present.Id), arriving.Source, out _);
        return status.Again == SecondStatus.KeepsStronger && state.Strength > numbers.Strength ? StackAnswer.KeepPresent(DoseRefusals.HasStronger)
            : isSame ? Renew(numbers with { HasGiven = state.HasGiven })
            : StackAnswer.Replace;
    }

    // Once for each time that somebody gets it.
    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        StatusDefinition status = Parameters(rule).Status.Definition;
        ActiveStatusState numbers = WorkOut(status, rule.World, rule.Owner, rule.Source, out string? fault);
        if (fault is not null)
        {
            rule.ReportError(fault);
        }
        SetState(rule, numbers);
        if (numbers.Seconds is { } seconds)
        {
            rule.SetTimeLeft(seconds);
        }
        for (int index = 0; index < status.Gives.Count; index++)
        {
            RuleParameters given = status.Gives.GetAt(index).Value;
            given = given is OverTime dose ? Doses.GetValue(dose, MakeDose) : given;
            rule.Attach(new Attach(rule.Owner, given) { Lasts = Lasts.WithRule }, out _).MayBeRefused();
        }
        rule.Request(_statuses.TellBegan, new StatusBegan(rule.Owner, status.Id, rule.Id, rule.Source)).Then((rule, _) =>
        {
            // Asked last, so it lands after all that was given. One of these may be over before the next one arrives.
            SetState(rule, State(rule) with { HasGiven = true });
            EndIfNothingIsLeft(rule);
        }).MayBeRefused();
    }

    public void React(RuleContext rule, in Renewed happened)
    {
        if (State(rule).IsRenewed)
        {
            SetState(rule, State(rule) with { IsRenewed = false });
            rule.Request(_statuses.TellRenewed, new StatusRenewed(rule.Owner, Parameters(rule).Status.Id, rule.Id, rule.Source)).MayBeRefused();
        }
    }

    public void React(RuleContext rule, in EndStatus happened)
    {
        if (Parameters(rule).Status.Definition.Is(happened.Status))
        {
            rule.End();
        }
    }

    public void React(RuleContext rule, in StartedRuleEnded happened)
    {
        if (State(rule).HasGiven)
        {
            EndIfNothingIsLeft(rule);
        }
    }

    public void React(RuleContext rule, in Ended happened)
    {
        if (happened.Reason != EndReason.OwnerRemoved)
        {
            rule.Request(_statuses.TellEnded, new StatusEnded(rule.Owner, Parameters(rule).Status.Id, rule.Id, happened.Reason)).MayBeRefused();
        }
    }

    // Such as a stun that was resisted. A status that gives nothing is a name alone, which stays.
    private static void EndIfNothingIsLeft(RuleContext rule)
    {
        if (Parameters(rule).Status.Definition.Gives.Count == 0)
        {
            return;
        }
        using RentedList<EntityId> left = new();
        rule.World.FindRulesAttachedBy(rule.Id, left.List);
        if (left.List.Count == 0)
        {
            rule.End();
        }
    }

    [IgnoreAllocation]
    private static StackAnswer Renew(in ActiveStatusState numbers) =>
        StackAnswer.Renew(numbers.Seconds ?? float.PositiveInfinity) with { State = numbers with { IsRenewed = true }, TakesSource = true, ReachesStarted = true };

    [IgnoreAllocation]
    private ActiveStatusState WorkOut(StatusDefinition status, WorldView world, EntityId owner, EntityId source, out string? fault)
    {
        fault = null;
        double[] values = status.Values.Count == 0 ? [] : new double[status.Values.Count];
        FactScope scope = FactScope.Rent(_names, world, FactNames.Owner, owner, CombatRules.Source, source);
        scope.MayLack = CombatRules.Source;
        try
        {
            for (int index = 0; index < values.Length; index++)
            {
                values[index] = Finite(status.Values.GetAt(index).Value.Evaluate(scope), ref fault);
            }
            ImmutableArray<double> kept = ImmutableCollectionsMarshal.AsImmutableArray(values);
            scope.About = new StatusNumbers(status, kept);
            double strength = status.Strength is { } formula ? Finite(formula.Evaluate(scope), ref fault) : 0;
            float? seconds = status.Seconds is { } time ? Math.Max(LeastSeconds, (float)Finite(time.Evaluate(scope), ref fault)) : null;
            return new(kept, strength, seconds, IsRenewed: false, HasGiven: false);
        }
        finally
        {
            scope.Return();
        }

        double Finite(double number, ref string? fault)
        {
            if (double.IsFinite(number))
            {
                return number;
            }
            fault = $"A number of the status '{status.Id}' is {number}, so it counts as 0.";
            return 0;
        }
    }
}
