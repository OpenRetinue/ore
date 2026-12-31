// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Threats;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Triggers;

namespace Ore.AI.Decisions;

internal enum DormantStage
{
    Lies,

    /// <summary>They have noticed an enemy and wait before they rise.</summary>
    Waits,

    Rises,
}

/// <param name="Stage">How far they are.</param>
/// <param name="By">Who woke them, by harm or as somebody of whom they were told, or the default.</param>
/// <param name="How">As what they noticed that one, or null as long as nobody woke them.</param>
/// <param name="Threat">What threat they felt then.</param>
internal readonly record struct DormantState(DormantStage Stage, WeakId By, DefinitionId? How, double Threat);

internal enum DormantTimer
{
    Rise,

    /// <summary>The fact gets its next value.</summary>
    Set,
}

internal sealed class DormantRule(BrainOptions options)
    : Rule<Dormant, DormantState>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<FactChanged>, IReactTo<Noticed>, IReactTo<Attacked>, IReactTo<StrikeRefused>, IReactTo<Harmed>,
        IReactTo<HarmRefused>, IReactTo<Signal>, IReactToTimer<DormantTimer>
{
    private static readonly Refusal LiesAlready = new("they lie there already") { Kind = new("ore:same-as-present") };

    private static readonly StackId Stack = new("ai:dormant");

    private readonly BrainOptions _options = options;

    /// <summary>Whether somebody lies there or is rising, and an alarm wakes them.</summary>
    public static bool WakesFromAlarm(WorldView world, EntityId who) =>
        world.FindParameters<Dormant>(who, alsoIdle: false) is { } dormant && WakesOn(dormant, DormantCause.Alarm);

    protected override StackId? GetStack(Dormant parameters) => Stack;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<Dormant> arriving) => StackAnswer.KeepPresent(LiesAlready);

    // A scene has them as anybody else, and they lie there or go on rising afterwards.
    protected override bool SleepsWhileHeld(Dormant parameters) => true;

    [IgnoreAllocation]
    protected override string? FindFault(Dormant parameters)
    {
        FactDefinition fact = parameters.Fact.Fact;
        if (parameters.Fact.Role != FactNames.Owner || fact.Type != FactType.Choice)
        {
            return $"'fact' is a choice of the owner, such as 'owner.sleep', and not '{parameters.Fact}'.";
        }
        if (fact.KeptBy is { } keeper)
        {
            return $"'{parameters.Fact}' is set only by {keeper}.";
        }
        if (!IsTime(parameters.WaitSeconds) || !IsTime(parameters.WaitSpreadSeconds))
        {
            return "'waitSeconds' and 'waitSpreadSeconds' are 0 or more.";
        }
        if (parameters.Rises is { } rises && (string.IsNullOrEmpty(rises.Clip) || !(rises.Seconds > 0) || !float.IsFinite(rises.Seconds)))
        {
            return "'rises' has a 'clip' and 'seconds' above 0.";
        }
        if (parameters.Sets.Count == 0)
        {
            return "'sets' needs a value that they have once they are up.";
        }
        float before = 0;
        foreach ((string value, float seconds) in parameters.Sets.OrderBy(set => IndexOf(fact, set.Key)))
        {
            if (IndexOf(fact, value) <= fact.DefaultValue)
            {
                return $"'{value}' of 'sets' is no value of '{fact.Id}' after its default.";
            }
            if (!IsTime(seconds) || seconds < before)
            {
                return $"'{value}' of 'sets' comes at {seconds} s, which is no time after that of the value before it.";
            }
            before = seconds;
        }
        return null;
    }

    private static bool IsTime(float seconds) => seconds >= 0 && float.IsFinite(seconds);

    private static int IndexOf(FactDefinition fact, string value)
    {
        for (int index = 0; index < fact.Values!.Count; index++)
        {
            if (fact.Values[index] == value)
            {
                return index;
            }
        }
        return -1;
    }

    public void React(RuleContext rule, in Attached happened)
    {
        if (IsUp(rule))
        {
            Finish(rule);
        }
        else if (Parameters(rule).WakesOn.Count == 0)
        {
            Rise(rule);
        }
        else
        {
            LookForKnown(rule);
        }
    }

    // Whoever came in sight meanwhile is not told of again.
    public void React(RuleContext rule, in Awoke happened)
    {
        if (State(rule).Stage != DormantStage.Rises && IsUp(rule))
        {
            Finish(rule);
        }
        else
        {
            LookForKnown(rule);
        }
    }

    // Content can say that they are up, such as a trigger.
    public void React(RuleContext rule, in FactChanged happened)
    {
        if (State(rule).Stage != DormantStage.Rises && happened.Fact == Parameters(rule).Fact.Fact && IsUp(rule))
        {
            Finish(rule);
        }
    }

    public void React(RuleContext rule, in Noticed happened)
    {
        _options.Awareness.TryGetKnown(rule.World, rule.Owner, happened.Other, out KnownOther known);
        Notice(rule, happened.Other, happened.How, happened.IsSeen, known.Threat);
    }

    public void React(RuleContext rule, in Attacked happened) => WakeByHarm(rule, happened.Outcome);

    public void React(RuleContext rule, in StrikeRefused happened) => WakeByHarm(rule, happened.Target, happened.Source, NoticedBy.Harm, 0);

    public void React(RuleContext rule, in Harmed happened) => WakeByHarm(rule, happened.Outcome);

    public void React(RuleContext rule, in HarmRefused happened) => WakeByHarm(rule, happened.Context.Target, happened.Context.Source, NoticedBy.Harm, 0);

    public void React(RuleContext rule, in Signal happened)
    {
        if (WakesOn(rule, DormantCause.Signal))
        {
            Rise(rule);
        }
    }

    public void ReactToTimer(RuleContext rule, DormantTimer timer, int times)
    {
        if (timer == DormantTimer.Rise)
        {
            Rise(rule);
            return;
        }
        Dormant dormant = Parameters(rule);
        float present = Present(rule);
        if (TryFindNext(dormant, present, out _, out float seconds))
        {
            SetWhatIsDue(rule, dormant, present, seconds);
        }
        else
        {
            End(rule);
        }
    }

    private void WakeByHarm(RuleContext rule, in HarmOutcome outcome)
    {
        if (outcome.Context.Target != rule.Owner || !WakesOn(rule, DormantCause.Harm) || State(rule).Stage == DormantStage.Rises)
        {
            return;
        }
        EntityId source = outcome.Context.Source;
        DefinitionId kind = _options.Awareness.Options.GetHarmKind(rule.World, outcome);
        double threat = outcome.LifeLost > 0 && rule.World.Exists(source)
            ? _options.Awareness.Threats.Of(rule.World, new ThreatMade(rule.Owner, source, kind, outcome.LifeLost) { Harm = outcome.Context })
            : 0;
        WakeByHarm(rule, rule.Owner, source, kind, threat);
    }

    private void WakeByHarm(RuleContext rule, EntityId target, EntityId source, DefinitionId kind, double threat)
    {
        if (target != rule.Owner || !WakesOn(rule, DormantCause.Harm) || State(rule).Stage == DormantStage.Rises)
        {
            return;
        }
        if (source != rule.Owner && rule.World.Exists(source))
        {
            SetState(rule, State(rule) with { By = new WeakId(source), How = kind, Threat = threat });
        }
        Rise(rule);
    }

    private void LookForKnown(RuleContext rule)
    {
        if (State(rule).Stage != DormantStage.Lies || !(WakesOn(rule, DormantCause.Sight) || WakesOn(rule, DormantCause.Alarm)))
        {
            return;
        }
        using RentedList<KnownOther> known = new();
        _options.Awareness.FindKnown(rule.World, rule.Owner, known.List);
        foreach (KnownOther one in known.List)
        {
            if (Notice(rule, one.Other, one.How, one.IsSeen, one.Threat))
            {
                return;
            }
        }
    }

    private bool Notice(RuleContext rule, EntityId other, DefinitionId how, bool isSeen, double threat)
    {
        if (State(rule).Stage != DormantStage.Lies
            || !(isSeen ? WakesOn(rule, DormantCause.Sight) : how == NoticedBy.Friend && WakesOn(rule, DormantCause.Alarm))
            || !rule.World.Exists(other) || !_options.IsHostile(rule.World, rule.Owner, other))
        {
            return false;
        }
        if (!isSeen)
        {
            SetState(rule, State(rule) with { By = new WeakId(other), How = how, Threat = threat });
        }
        Dormant dormant = Parameters(rule);
        float wait = dormant.WaitSeconds + (dormant.WaitSpreadSeconds * (float)rule.Random.NextDouble());
        if (wait > 0)
        {
            SetState(rule, State(rule) with { Stage = DormantStage.Waits });
            rule.StartTimer(DormantTimer.Rise, wait);
        }
        else
        {
            Rise(rule);
        }
        return true;
    }

    private void Rise(RuleContext rule)
    {
        if (State(rule).Stage == DormantStage.Rises)
        {
            return;
        }
        rule.StopTimer(DormantTimer.Rise);
        SetState(rule, State(rule) with { Stage = DormantStage.Rises });
        Dormant dormant = Parameters(rule);
        if (dormant.Rises is { } rises)
        {
            Play(rule, rises);
        }
        SetWhatIsDue(rule, dormant, Present(rule), 0);
    }

    // They rise once. A blow that wakes them can also kill them, and then the order is refused.
    [IgnoreAllocation]
    private static void Play(RuleContext rule, RisingClip rises) => rule.Attach(new Attach(rule.Owner, new Animate(rises.Clip, rises.Seconds)), out _).MayBeRefused();

    // What it asks for has not landed yet, so the value is handed on.
    private void SetWhatIsDue(RuleContext rule, Dormant dormant, float value, float elapsed)
    {
        while (TryFindNext(dormant, value, out float next, out float seconds))
        {
            if (seconds > elapsed)
            {
                rule.StartTimer(DormantTimer.Set, seconds - elapsed);
                return;
            }
            Set(rule, dormant, next);
            value = next;
        }
        if (elapsed > 0)
        {
            End(rule);
        }
        else
        {
            // They notice a blow by themselves in this step too, and the threat would count twice.
            rule.StartTimer(DormantTimer.Set, 1f / rule.World.TicksPerSecond);
        }
    }

    // They may have forgotten who woke them by now, or have had their eyes shut.
    private void End(RuleContext rule)
    {
        DormantState state = State(rule);
        if (rule.World.TryResolve(state.By, out EntityId by))
        {
            _options.Awareness.Remind(rule, rule.Owner, by, state.How!.Value, state.Threat);
        }
        rule.End();
    }

    private static void Finish(RuleContext rule)
    {
        Dormant dormant = Parameters(rule);
        float value = Present(rule);
        while (TryFindNext(dormant, value, out float next, out _))
        {
            value = next;
        }
        if (value > Present(rule))
        {
            Set(rule, dormant, value);
        }
        rule.End();
    }

    private static void Set(RuleContext rule, Dormant dormant, float value) => rule.SetFact(new SetFact(dormant.Fact.Fact, value, rule.Owner));

    private static bool TryFindNext(Dormant dormant, float value, out float next, out float seconds)
    {
        IReadOnlyList<string> values = dormant.Fact.Fact.Values!;
        for (int index = (int)value + 1; index < values.Count; index++)
        {
            if (dormant.Sets.TryGetValue(values[index], out seconds))
            {
                next = index;
                return true;
            }
        }
        (next, seconds) = (value, 0);
        return false;
    }

    private static float Present(RuleContext rule) => rule.World.GetFact(Parameters(rule).Fact.Fact, rule.Owner);

    private static bool IsUp(RuleContext rule) => Present(rule) > Parameters(rule).Fact.Fact.DefaultValue;

    private static bool WakesOn(RuleContext rule, DormantCause cause) => WakesOn(Parameters(rule), cause);

    private static bool WakesOn(Dormant dormant, DormantCause cause)
    {
        IReadOnlyList<DormantCause> causes = dormant.WakesOn;
        for (int index = 0; index < causes.Count; index++)
        {
            if (causes[index] == cause)
            {
                return true;
            }
        }
        return false;
    }
}
