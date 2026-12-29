// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Lets arriving rules meet those in their stack, and keeps only the strongest of them awake.</content>
internal sealed partial class RuleRunner
{
    private const SleepReasons OwnerIsGone = SleepReasons.OwnerDead | SleepReasons.OwnerAway;

    // With Lasts.WithRule.
    private const SleepReasons EndsWhatWasStarted = SleepReasons.OwnerDead | SleepReasons.NotInUse | SleepReasons.NeedFails;

    private const int DeepestCheck = 16;

    // Rules that fell asleep or woke since another one became the strongest, until their owner is settled.
    private readonly List<EntityId> _switchedOff = [];
    private readonly List<EntityId> _switchedOn = [];

    // Those that make room for the rule that is checked or attached. Their strength and their claims do not count against it.
    private List<EntityId> _givingWay = [];

    // How the rules of an owner compare at equal strength, while they are settled.
    private readonly Dictionary<EntityId, int> _ranks = [];

    // The plan that the check of a landing attach made, for the resolving that follows it at once.
    private Attach _checkedAttach;
    private StackPlan? _checkedPlan;
    private bool _hasCheckedPlan;

    private int _checks;

    // Plans that were landed or refused, kept to be used again. One that is not given back is only garbage.
    private readonly Stack<StackPlan> _freePlans = new();

    // Whether only strength is compared. Whatever else keeps a rule asleep counts as it did when its owner was last settled.
    private bool _isSwitching;

    public bool TryGetState<TState>(EntityId use, out TState state)
        where TState : struct
    {
        state = default;
        return Store.Get(use, _schema.Rule).Declaration.State is StateKind<TState> kind && Store.TryGet(use, kind, out state);
    }

    /// <summary>Why a rule could not be attached now, or null. Nothing is used up for the answer.</summary>
    public Refusal? CheckOnly(in Attach attach)
    {
        Attach complete = Complete(attach, default);
        BeginCheck();
        RuleQuestions.Mark before = Questions.MarkNow();
        // A rule that is asked may check another attach, so each depth has its own.
        Participants participants = _freeParticipants.TryPop(out Participants? free) ? free : new Participants(this);
        try
        {
            return RequestsOf(_schema.Attach).Check(this, participants, complete);
        }
        finally
        {
            _freeParticipants.Push(participants);
            Questions.Forget(before);
            _checks--;
        }
    }

    // A rule that is asked may check something itself, for which it is asked again.
    private void BeginCheck()
    {
        if (_checks == DeepestCheck)
        {
            throw new QuestionException("Rules ask without end whether something can be done.");
        }
        _checks++;
    }

    /// <summary>Checks an attach that lands, and keeps its plan for <see cref="PlanStackAfterCheck"/>.</summary>
    public Refusal? CheckAttachToLand(in Attach attach)
    {
        Refusal? refusal = CheckAttach(attach, out StackPlan? plan);
        if (refusal is not null)
        {
            ReleasePlan(plan);
            plan = null;
        }
        (_checkedAttach, _checkedPlan, _hasCheckedPlan) = (attach, plan, refusal is null);
        return refusal;
    }

    /// <summary>The plan that the check of the same attach made, or a new one if that was not the last check.</summary>
    public StackPlan? PlanStackAfterCheck(in Attach attach)
    {
        if (!_hasCheckedPlan || !_checkedAttach.Equals(attach))
        {
            return PlanStack(attach);
        }
        StackPlan? plan = _checkedPlan;
        (_checkedAttach, _checkedPlan, _hasCheckedPlan) = (default, null, false);
        return plan;
    }

    public Refusal? CheckAttach(in Attach attach, out StackPlan? plan)
    {
        plan = null;
        if ((CheckThatItHasItsTurn(attach)
            ?? CheckThatItCanLast(attach)
            ?? CheckThatItMayEnd(attach)
            ?? OnGround.CheckThatItCanWalk(attach.Parameters, attach.Owner)
            ?? OnGround.CheckThatItCanBeMoved(attach.Parameters, attach.Owner)
            ?? OnGround.CheckThatItCanFace(attach.Parameters, attach.Owner)
            ?? CheckHolds(attach)) is { } refusal)
        {
            return refusal;
        }
        plan = PlanStack(attach);
        if (plan is null)
        {
            return CheckStart(attach) ?? FindStop(attach) ?? CheckClaims(attach, ReasonsFor(attach));
        }
        if (plan.Refusal is not null)
        {
            return plan.Refusal;
        }
        if (plan.Renewed != default)
        {
            return CheckNewBond(plan) ?? CheckClaims(plan.Attach, reasons: null);
        }
        if (plan.Attach.Parameters != attach.Parameters && CheckThatItCanLast(plan.Attach) is { } newRefusal)
        {
            return newRefusal;
        }
        if (CheckStart(plan.Attach, plan.IsAhead) is { } cannotStart)
        {
            return cannotStart;
        }
        List<EntityId> outer = _givingWay;
        using RentedList<EntityId> givingWay = new();
        plan.ListGivingWay(givingWay.List);
        _givingWay = givingWay.List;
        try
        {
            SleepReasons reasons = ReasonsInStack(plan.Attach, plan.Strength, plan.Shares);
            if (reasons == SleepReasons.None && plan.Strength is not null)
            {
                AddCompetitors(plan.Attach, plan.Shares, _givingWay);
            }
            return (plan.IsAhead ? null : FindStop(plan.Attach)) ?? CheckClaims(plan.Attach, reasons);
        }
        finally
        {
            _givingWay = outer;
        }
    }

    internal StackPlan RentPlan(in Attach attach) => _freePlans.TryPop(out StackPlan? plan) ? plan.Reset(attach) : new StackPlan(attach);

    /// <summary>Gives a plan back when nothing reads it any more.</summary>
    internal void ReleasePlan(StackPlan? plan)
    {
        if (plan is not null)
        {
            _freePlans.Push(plan);
        }
    }

    /// <summary>Asks an arriving rule what happens with those in its stack, or returns null if it has none.</summary>
    /// <exception cref="InvalidOperationException">The answer does not fit the rules.</exception>
    public StackPlan? PlanStack(in Attach attach)
    {
        RuleDeclaration arriving = _schema.RuleOf(attach.Parameters);
        if (arriving.GetStack(attach.Parameters) is not { } stack)
        {
            return null;
        }
        if (stack.IsLine)
        {
            return PlanLine(attach, arriving, stack);
        }
        StackPlan plan = RentPlan(attach);
        EntityId source = attach.Source ?? default;
        foreach (EntityId use in OwnerRules.Of(attach.Owner) ?? _none)
        {
            if (!Exists(use) || _ending.Contains(use) || IsOver(use) || !IsInStack(use, stack, source))
            {
                continue;
            }
            switch (Meet(plan, use, arriving, stack, source).Kind)
            {
                case StackAnswerKind.KeepPresent:
                    return plan;
                case StackAnswerKind.Renew:
                    plan.ClearReplaced();
                    AttachedRule present = Store.Get(use, _schema.Rule);
                    plan.Strength = present.Declaration.GetStrength(present.Parameters, Store, use, plan.Renewal.State);
                    return plan;
                case StackAnswerKind.Replace:
                    plan.Replace(use);
                    break;
            }
        }
        plan.Strength = arriving.GetStrength(plan.Attach.Parameters, Store, default, state: null);
        return plan;
    }

    // Asks an arriving rule about one that is there, and notes its answer. Who is replaced and what strength follows is left open.
    private StackAnswer Meet(StackPlan plan, EntityId use, RuleDeclaration arriving, StackId stack, EntityId source)
    {
        AttachedRule present = Store.Get(use, _schema.Rule);
        StackAnswer answer = arriving.Meet(new PresentRule(this, use, present.Parameters), plan.Attach.Parameters, source, plan.Attach.Asker);
        switch (answer.Kind)
        {
            case StackAnswerKind.KeepPresent:
                plan.Refusal = answer.Refusal;
                break;
            case StackAnswerKind.Renew:
                if (answer.State is { } state && !present.Declaration.FitsState(state))
                {
                    throw new InvalidOperationException(
                        $"'{arriving.Name}' renews '{present.Declaration.Name}' with a {state.GetType().Name}, which is not its state.");
                }
                plan.Renewed = use;
                plan.Renewal = answer;
                break;
            case StackAnswerKind.Replace when answer.Parameters is { } parameters:
                plan.Attach = WithParameters(plan.Attach, parameters, arriving, stack);
                break;
        }
        return answer;
    }

    private Attach WithParameters(in Attach attach, RuleParameters parameters, RuleDeclaration arriving, StackId stack)
    {
        if (parameters.GetType() != arriving.ParametersType || arriving.GetStack(parameters) != stack)
        {
            throw new InvalidOperationException(
                $"'{arriving.Name}' replaces a rule with {parameters.GetType().Name} that belong to another rule or another stack.");
        }
        return attach with { Parameters = parameters, Claims = DeclaredClaims(parameters, attach.Owner, IsOfStep(attach)) };
    }

    private Refusal? CheckNewBond(StackPlan plan) =>
        MovesBond(plan, out _, out EntityId source) && (!Exists(source) || ConditionOf(source) == LifeCondition.Dead)
            ? BoundGoneOrDead
            : null;

    private bool MovesBond(StackPlan plan, out EntityId bond, out EntityId source)
    {
        (bond, source) = (default, plan.Attach.Source ?? default);
        EntityId before = SourceOf(plan.Renewed);
        if (!plan.Renewal.TakesSource || source == default || before == default || source == before)
        {
            return false;
        }
        foreach (EntityId held in Store.Sources(plan.Renewed, _schema.BondOf))
        {
            if (Store.TryGetTarget(held, _schema.BoundTo, out EntityId target) && target == before)
            {
                bond = held;
                return true;
            }
        }
        return false;
    }

    /// <summary>Attaches a rule after everything was checked, or renews one in its place. Maxima are compared once, after all of it.
    /// </summary>
    public void Attach(in Attach attach, StackPlan? plan)
    {
        if (plan is not null && plan.Renewed != default)
        {
            Renew(attach, plan);
            return;
        }
        Attach wanted = plan?.Attach ?? attach;
        EntityId use = wanted.Use;
        _pending.Remove(use);
        LinkToAsker(use, wanted.Asker, wanted.Lasts);
        if (!wanted.IsOfNewEntity)
        {
            NoteMaxima(wanted.Owner, _schema.RuleOf(wanted.Parameters).Contributes || plan is not null);
        }
        (bool held, List<EntityId> outer) = (_holdsCuts, _givingWay);
        _holdsCuts = true;
        using RentedList<EntityId> givingWay = new();
        plan?.ListGivingWay(givingWay.List);
        _givingWay = plan is null ? outer : givingWay.List;
        try
        {
            AttachAlone(wanted, plan?.Strength, plan?.Shares ?? default);
            if (plan is { IsAhead: true })
            {
                Store.Set(use, _schema.Step);
            }
            if (plan is not null && plan.Shares != default)
            {
                Store.Link(plan.IsBeside ? use : plan.Shares, _schema.Beside, plan.IsBeside ? plan.Shares : use);
            }
            foreach (EntityId entity in wanted.BoundTo ?? [])
            {
                EntityId bond = Store.Create();
                Store.Link(bond, _schema.BondOf, use);
                Store.Link(bond, _schema.BoundTo, entity);
            }
            if (wanted.WhileInside != default)
            {
                Store.Link(use, _schema.WhileInside, wanted.WhileInside);
            }
            if (IsItem(wanted.Owner))
            {
                // It may have moved since the rule was asked for.
                Reclaim(use);
            }
            else
            {
                TakeClaims(use, wanted.Claims);
            }
            if (plan?.Strength is not null)
            {
                SettleStrongest(wanted.Owner);
            }
            EndReplaced(plan?.Replaced ?? [], wanted.IsOfNewEntity);
            EndInterrupted(plan?.Interrupted ?? []);
        }
        finally
        {
            (_holdsCuts, _givingWay) = (held, outer);
        }
        CutToMaxima();
    }

    private void EndReplaced(IReadOnlyList<EntityId> uses, bool isOfNewEntity)
    {
        for (int index = 0; index < uses.Count; index++)
        {
            EntityId use = uses[index];
            // It may have been bound to the one before it.
            if (!Exists(use))
            {
                continue;
            }
            if (isOfNewEntity)
            {
                Store.Set(use, _schema.NeverAwake);
            }
            EndRule(use, EndReason.Replaced);
        }
    }

    private void Renew(in Attach attach, StackPlan plan)
    {
        (EntityId use, EntityId source) = (plan.Renewed, attach.Source ?? default);
        DropNew(attach.Use);
        if (!attach.IsOfNewEntity)
        {
            NoteMaxima(attach.Owner, mayChange: true);
        }
        RuleDeclaration declaration = Store.Get(use, _schema.Rule).Declaration;
        if (plan.Renewal.State is { } state)
        {
            declaration.SetState(Store, use, state);
        }
        if (MovesBond(plan, out EntityId bond, out _))
        {
            Store.Link(bond, _schema.BoundTo, source);
        }
        if (plan.Renewal.TakesSource && source != default)
        {
            Store.Set(use, _schema.Source, new WeakId(source));
            DefinitionId ability = attach.Ability != default ? attach.Ability : AbilityOf(attach.Asker);
            // Set to none only where the rule comes from an ability, which would count for the new source otherwise.
            if (ability != AbilityOf(use))
            {
                Store.Set(use, _schema.Ability, ability);
            }
        }
        if (plan.Strength is { } strength)
        {
            Store.Set(use, _schema.Strength, strength);
        }
        else
        {
            Store.Clear(use, _schema.Strength);
        }
        NoteChangeOfRule(use);
        List<EntityId>? started = plan.Renewal.ReachesStarted ? ListRulesWith(use, attach.Owner) : null;
        for (int index = 0; index < started?.Count; index++)
        {
            EntityId other = started[index];
            if (Store.TryGet(use, _schema.Source, out WeakId renewedBy))
            {
                Store.Set(other, _schema.Source, renewedBy);
            }
            NoteChangeOfRule(other);
        }
        bool countsOn = Store.TryGet(use, _schema.Duration, out RuleDuration before) && before.StoppedAt is not null
            ? before.CountsOn
            : DurationCountsWhileAsleep(use);
        SetTimeLeft(use, plan.Renewal.TimeLeft, countsOn);
        // It hears of this first, since it may be too weak now to stay awake. One of a new entity does not know yet that it is there.
        if (!attach.IsOfNewEntity)
        {
            TellRule(use, new Renewed(source));
            for (int index = 0; index < started?.Count; index++)
            {
                TellRule(started[index], new Renewed(source));
            }
        }
        if (started is not null)
        {
            ReturnList(started);
        }
        SettleStrongest(attach.Owner);
        CutToMaxima();
        EndReplaced(plan.Replaced, attach.IsOfNewEntity);
    }

    private List<EntityId> ListRulesWith(EntityId use, EntityId owner)
    {
        List<EntityId> started = ListSources(use, _schema.EndsWith);
        for (int index = started.Count - 1; index >= 0; index--)
        {
            if (!IsRule(started[index]) || OwnerOf(started[index]) != owner)
            {
                started.RemoveAt(index);
            }
        }
        return started;
    }

    private bool IsInStack(EntityId use, StackId stack, EntityId source)
    {
        AttachedRule attached = Store.Get(use, _schema.Rule);
        return attached.Declaration.GetStack(attached.Parameters) == stack && (!stack.IsPerSource || SourceOf(use) == source);
    }

    // Whether its time has run out, although it has not ended yet.
    private bool IsOver(EntityId use) =>
        _runningOut.Contains(use)
            || (Store.Has(use, _schema.Asleep)
                && Store.TryGet(use, _schema.Duration, out RuleDuration duration)
                && duration.HasRunOut(Tick));

    // Whether nothing but these reasons would keep a use asleep. One that is about to end is no rival.
    private bool CanCompete(EntityId use, SleepReasons spared) =>
        Exists(use)
            && !_givingWay.Contains(use)
            && !IsOver(use)
            && EndOf(use) is null
            && (OtherReasonsFor(use) & ~spared) == SleepReasons.None;

    private SleepReasons OtherReasonsFor(EntityId use) =>
        _isSwitching
            ? SleepReasonsOf(use) & ~SleepReasons.NotStrongest
            : ReasonsFor(AsAttach(use));

    // Why a rule that is to be attached would sleep. At equal strength the one that is there stays.
    private SleepReasons ReasonsInStack(in Attach attach, double? strength, EntityId shares)
    {
        SleepReasons reasons = ReasonsFor(attach);
        if (strength is null || (reasons & ~OwnerIsGone) != SleepReasons.None)
        {
            return reasons;
        }
        StackId stack = _schema.RuleOf(attach.Parameters).GetStack(attach.Parameters)!.Value;
        SleepReasons spared = reasons == SleepReasons.None ? SleepReasons.None : OwnerIsGone;
        foreach (EntityId use in OwnerRules.Of(attach.Owner) ?? _none)
        {
            if (Store.TryGet(use, _schema.Strength, out double present)
                && present >= strength
                && use != shares
                && IsInStack(use, stack, attach.Source ?? default)
                && CanCompete(use, spared))
            {
                return reasons | SleepReasons.NotStrongest;
            }
        }
        return reasons;
    }

    // One that sleeps for another reason than a stronger one goes on holding what it may keep meanwhile.
    private bool KeepsItsClaims(EntityId use) => Exists(use) && OtherReasonsFor(use) != SleepReasons.None;

    private void AddCompetitors(in Attach attach, EntityId shares, List<EntityId> competitors)
    {
        StackId stack = _schema.RuleOf(attach.Parameters).GetStack(attach.Parameters)!.Value;
        foreach (EntityId use in OwnerRules.Of(attach.Owner) ?? _none)
        {
            if (Store.Has(use, _schema.Strength)
                && use != shares
                && IsInStack(use, stack, attach.Source ?? default)
                && !KeepsItsClaims(use))
            {
                competitors.Add(use);
            }
        }
    }

    // Whether only one of two uses can be awake.
    private bool Competes(EntityId one, EntityId other)
    {
        if (!Store.Has(one, _schema.Strength) || !Store.Has(other, _schema.Strength) || OwnerOf(one) != OwnerOf(other)
            || IsBeside(one, other) || IsBeside(other, one))
        {
            return false;
        }
        AttachedRule attached = Store.Get(one, _schema.Rule);
        return IsInStack(other, attached.Declaration.GetStack(attached.Parameters)!.Value, SourceOf(one));
    }

    private bool IsStrongest(EntityId use, SleepReasons spared)
    {
        double strength = Store.Get(use, _schema.Strength);
        foreach (EntityId other in OwnerRules.Of(OwnerOf(use)) ?? _none)
        {
            if (other != use
                && Store.TryGet(other, _schema.Strength, out double present)
                && present >= strength
                && Competes(use, other)
                && CanCompete(other, spared)
                && (present > strength || ComesBefore(other, use)))
            {
                return false;
            }
        }
        return true;
    }

    // At equal strength: who is awake, then who was before all slept, then who was attached first.
    private bool ComesBefore(EntityId one, EntityId other)
    {
        int order = RankOf(one).CompareTo(RankOf(other));
        return order != 0 ? order < 0 : one.Serial < other.Serial;
    }

    private int RankOf(EntityId use) =>
        _ranks.TryGetValue(use, out int noted) ? noted
            : SleepReasonsOf(use) is var reasons && reasons == SleepReasons.None ? 0
            : (reasons & SleepReasons.NotStrongest) != SleepReasons.None ? 2
            : 1;

    // They fall asleep and wake one after the other, and those that come later are compared with what the others were before.
    private void NoteRanks(EntityId owner)
    {
        _ranks.Clear();
        foreach (EntityId use in OwnerRules.Of(owner) ?? _none)
        {
            if (Exists(use) && Store.Has(use, _schema.Strength))
            {
                _ranks[use] = RankOf(use);
            }
        }
    }

    // Lets the strongest of each stack take over at once, with its claims. They are told when their owner is settled.
    private void SettleStrongest(EntityId owner)
    {
        if (!Exists(owner))
        {
            return;
        }
        int before = _switchedOff.Count + _switchedOn.Count;
        _isSwitching = true;
        NoteRanks(owner);
        try
        {
            foreach (EntityId use in OwnerRules.Of(owner) ?? _none)
            {
                // One whose time is over waits for its end alone, and this must not put it off.
                if (Exists(use)
                    && !_givingWay.Contains(use)
                    && !_runningOut.Contains(use)
                    && Store.Has(use, _schema.Strength)
                    && EndOf(use) is null)
                {
                    Settle(use, owner, _switchedOff, _switchedOn);
                }
            }
        }
        finally
        {
            _isSwitching = false;
            _ranks.Clear();
        }
        if (_switchedOff.Count + _switchedOn.Count != before || _overdue.Count > 0)
        {
            SettleLater(owner);
        }
    }

    private void TakeSwitched(List<EntityId> switched, EntityId owner, List<EntityId> taken)
    {
        for (int index = switched.Count - 1; index >= 0; index--)
        {
            if (OwnerOf(switched[index]) == owner)
            {
                taken.Add(switched[index]);
                switched.RemoveAt(index);
            }
        }
    }
}
