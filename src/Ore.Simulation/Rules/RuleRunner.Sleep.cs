// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Microsoft.Extensions.Logging;
using Ore.Simulation.Actors;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <content>Lets rules sleep, wake and end with what happens to their owners.</content>
internal sealed partial class RuleRunner
{
    private static readonly Refusal OwnerHasDied = new("its owner is dead") { Kind = new("ore:owner-dead") };
    private static readonly Refusal OwnerHasLeft = new("its owner is away") { Kind = new("ore:owner-away") };
    private static readonly Refusal OwnerIsDown = new("its owner is down") { Kind = new("ore:owner-down") };
    private static readonly Refusal BoundGoneOrDead = new("what it was to be bound to is gone or dead") { Kind = new("ore:bound-gone") };
    private static readonly Refusal Outside = new("its owner is not inside the volume") { Kind = new("ore:outside") };
    private static readonly Refusal PartnerEnded = new("the rule that it was to end with has ended") { Kind = new("ore:asker-ended") };
    private static readonly Refusal PartnerAsleep = new("the rule that it was to end with sleeps") { Kind = new("ore:asker-asleep") };

    // Whose rules may have to sleep, end or wake after the operation that is landing.
    private readonly List<EntityId> _toSettle = [];

    // Rules that are awake and were not told yet, with why they slept. One that never heard that it slept has no reason.
    private readonly Dictionary<EntityId, SleepReasons> _waking = [];

    // Rules whose time ran out while they slept. They hear only their overdue timers and their end.
    private readonly HashSet<EntityId> _runningOut = [];

    // Rules that are to end, and why, unless that is over again before the first one is told.
    private readonly Dictionary<EntityId, (EndReason Reason, Refusal? Why)> _toEnd = [];

    // Those for whom it was over. The second time they end all the same, or rules could stop and spare each other for ever.
    private readonly HashSet<EntityId> _spared = [];

    private readonly List<RuleRequest> _wakeRequests = [];
    private readonly List<(ulong Key, RuleTimer Timer)> _timers = [];
    private readonly List<(EntityId Use, int Index, ulong Key)> _overdue = [];

    // Whose maximum is worked out, and whether their sleeping rules answer. That goes through all of their rules, so it waits until a rule is asked.
    private EntityId _maximumOf;
    private bool? _countsSleeping;

    // Who was found to be here, and at which number of changes. Two that share a place only make more be looked at again.
    private readonly (EntityId Owner, long Changes)[] _here = new (EntityId, long)[64];

    // The call that is being made tells of something after which a rule may end or sleep.
    private bool _isFarewell;

    public bool IsAwake(EntityId use) => Exists(use) && IsRule(use) && !Store.Has(use, _schema.Asleep);

    /// <summary>The same, also while a question is answered as if something had happened.</summary>
    public bool IsAwakeAsIf(EntityId use) => Exists(use) && IsRule(use) && (IsAskedAsIf(use) ? WouldBeAwake(use) : !Store.Has(use, _schema.Asleep));

    /// <summary>Lets the rules of an owner answer that sleep because it is gone or was until now, and returns for whom this was asked before.
    /// </summary>
    public EntityId CountSleepingRulesOf(EntityId owner)
    {
        EntityId before = _maximumOf;
        (_maximumOf, _countsSleeping) = (owner, null);
        return before;
    }

    private EntityId CountedOwner => _maximumOf != default && (_countsSleeping ??= !IsHere(_maximumOf)) ? _maximumOf : default;

    // To look at all items and rules of somebody takes longer than to find a maximum that is kept.
    private bool IsHere(EntityId owner)
    {
        if (TakesAsGiven)
        {
            return !IsOrWasGone(owner);
        }
        long changes = CountChangesOfPresence();
        ref (EntityId Owner, long Changes) here = ref _here[owner.Slot % _here.Length];
        if (here == (owner, changes))
        {
            return true;
        }
        if (IsOrWasGone(owner))
        {
            return false;
        }
        here = (owner, changes);
        return true;
    }

    // Rises with everything that can let IsOrWasGone say yes where it said no. An item gets a wearer, or passes to another one, only together with the lists that are counted here.
    // A rule falls asleep with its owner only while that one is dead or away by these numbers, so it is not counted.
    private long CountChangesOfPresence() =>
        Store.CountChanges(_schema.Away) + Store.CountChanges(_schema.Idle) + Store.CountChanges(_schema.Holder)
            + (_schema.Life?.CountChangesOfCondition(Store) ?? 0) + _itemsInUse.Changes + (_pieces?.Items.Changes ?? 0);

    private bool IsOrWasGone(EntityId owner, bool onlyOfStep = false)
    {
        if (ReasonsOf(owner, onlyOfStep) != SleepReasons.None)
        {
            return true;
        }
        if (OwnerRules.Of(owner) is { } uses)
        {
            foreach (EntityId use in uses)
            {
                if ((SleepReasonsOf(use) & OwnerIsGone) != SleepReasons.None && (!onlyOfStep || IsOfStep(use)))
                {
                    return true;
                }
            }
        }
        foreach (EntityId item in ItemsActing(owner))
        {
            if (IsOrWasGone(item, ActsOnlyForItsSet(item)))
            {
                return true;
            }
        }
        return false;
    }

    // Whether a rule will answer once its owner is back, or does now. Who is the strongest then is worked out anew, since the time
    // of another one may have run out meanwhile.
    private bool CountsForOwner(EntityId use)
    {
        SleepReasons reasons = SleepReasonsOf(use);
        // What an item that was put away can have does not change either.
        SleepReasons spared = OwnerOf(use) != CountedOwner ? OwnerIsGone
            : OwnerIsGone | SleepReasons.NotInUse | (IsItem(CountedOwner) ? SleepReasons.NeedFails : SleepReasons.None);
        return (reasons & ~(spared | SleepReasons.NotStrongest)) == SleepReasons.None
            && !IsOver(use)
            && (!Store.Has(use, _schema.Strength) || IsStrongest(use, spared));
    }

    public bool IsAway(EntityId entity) => Store.Has(entity, _schema.Away);

    /// <summary>Whether somebody away only sleeps where they are, as <see cref="LeaveWorld.StaysInVolumes"/> says.</summary>
    public bool StaysInVolumes(EntityId entity) => Store.Has(entity, _schema.StaysInVolumes);

    /// <summary>Whether somebody away is sure to come back, as <see cref="LeaveWorld.KeepsBonds"/> says.</summary>
    public bool KeepsBonds(EntityId entity) => Store.Has(entity, _schema.KeepsBonds);

    public bool IsHeldAway(EntityId entity)
    {
        foreach (LinkKind kind in _schema.HoldingLinks)
        {
            if (Store.TryGetTarget(entity, kind, out EntityId holder) && IsAway(holder))
            {
                return true;
            }
        }
        return false;
    }

    public Request<Left> AskToLeave(LeaveWorld request, EntityId asker) => AskFor(_schema.Leave, request, asker);

    public Request<Returned> AskToReturn(EntityId entity, float? within, EntityId asker) =>
        AskFor(_schema.Return, new ReturnToWorld(entity) { Within = within }, asker);

    /// <summary>What <see cref="World.IsAskedToLeaveOrReturn"/> says yes to, until it lands.</summary>
    public HashSet<EntityId> AskedToLeaveOrReturn { get; } = [];

    /// <summary>What else <see cref="World.IsAskedToMove"/> says yes to, until it lands.</summary>
    public HashSet<EntityId> AskedToMove { get; } = [];

    /// <summary>Takes an entity out of the active world or back, with all that it holds.</summary>
    /// <param name="entity">The entity.</param>
    /// <param name="isAway">Whether it goes.</param>
    /// <param name="staysInVolumes">As <see cref="LeaveWorld.StaysInVolumes"/>.</param>
    /// <param name="keepsBonds">As <see cref="LeaveWorld.KeepsBonds"/>.</param>
    public void SetAway(EntityId entity, bool isAway, bool staysInVolumes = false, bool keepsBonds = false)
    {
        List<EntityId> group = RentList();
        ListWithHeld(entity, group);
        for (int index = 0; index < group.Count; index++)
        {
            if (isAway && keepsBonds)
            {
                Store.Set(group[index], _schema.KeepsBonds);
            }
            else
            {
                Store.Clear(group[index], _schema.KeepsBonds);
            }
            if (isAway)
            {
                Store.Set(group[index], _schema.Away);
                if (staysInVolumes)
                {
                    Store.Set(group[index], _schema.StaysInVolumes);
                }
                else
                {
                    Store.Clear(group[index], _schema.StaysInVolumes);
                }
                NoteAway(group[index], isAway: true);
            }
            else if (Store.Clear(group[index], _schema.Away))
            {
                if (Store.Clear(group[index], _schema.StaysInVolumes))
                {
                    // It was there as a sleeper.
                    OnGround.Bodies.Remove(group[index].Value);
                }
                _returning.Add(group[index]);
                OnGround.NoteArrival(group[index]);
                NoteAway(group[index], isAway: false);
            }
            OnGround.UpdateIndex(group[index]);
            SettleGroupOf(group[index]);
            NoteChange(group[index]);
            SettleLater(group[index]);
        }
        ReturnList(group);
    }

    internal void ListWithHeld(EntityId entity, List<EntityId> group)
    {
        group.Add(entity);
        for (int index = 0; index < group.Count; index++)
        {
            foreach (LinkKind kind in _schema.HoldingLinks)
            {
                List<EntityId> held = ListSources(group[index], kind);
                foreach (EntityId item in held)
                {
                    if (!group.Contains(item))
                    {
                        group.Add(item);
                    }
                }
                ReturnList(held);
            }
        }
    }

    /// <summary>Takes what got another holder to where that one is.</summary>
    public void FollowHolder(EntityId entity, LinkKind kind, EntityId holder)
    {
        if (IsAway(entity) != IsAway(holder) && _schema.HoldingLinks.Contains(kind))
        {
            SetAway(entity, IsAway(holder));
        }
    }

    public void SettleLater(EntityId owner)
    {
        JudgeLater(owner);
        AddToSettle(owner);
    }

    private void AddToSettle(EntityId owner)
    {
        if (!_toSettle.Contains(owner))
        {
            _toSettle.Add(owner);
        }
        foreach (EntityId item in ItemsActing(owner))
        {
            if (!_toSettle.Contains(item))
            {
                _toSettle.Add(item);
            }
        }
    }

    /// <summary>Lets the rules of those who died, came back, left or returned sleep, end or wake, after everyone was told.
    /// </summary>
    private void Settle()
    {
        if (_toSettle.Count == 0 && !HasToJudge)
        {
            CutAfterSettling();
            return;
        }
        // Rules that sleep or end may let go of others, who are then added.
        while (true)
        {
            // First what counts, so that nothing wakes that has to sleep again.
            JudgeAll();
            if (_toSettle.Count == 0)
            {
                break;
            }
            EntityId owner = _toSettle[0];
            _toSettle.RemoveAt(0);
            Settle(owner);
            // Its rules have fallen asleep for the one who had it. Now they may wake for the one who has it.
            if (_passing.Remove(owner))
            {
                if (IsInUse(owner))
                {
                    _toReclaim.Add(owner);
                }
                _pieces?.ToReclaim.Add(owner);
                SettleLater(owner);
            }
        }
        CutAfterSettling();
        _toEnd.Clear();
        _spared.Clear();
        _timesJudged.Clear();
        TellClaimChanges();
        // Nothing else that was asked for lands before they are awake.
        _asked.InsertRange(0, _wakeRequests);
        _wakeRequests.Clear();
    }

    public Refusal? CheckThatItCanLast(in Attach attach)
    {
        if (EndOf(LifetimeOf(attach), attach.Owner) is { } reason)
        {
            return reason switch
            {
                EndReason.OwnerDied => OwnerHasDied,
                EndReason.OwnerLeft => OwnerHasLeft,
                _ => OwnerIsDown,
            };
        }
        foreach (EntityId entity in attach.BoundTo ?? [])
        {
            if (!Exists(entity) || ConditionOf(entity) == LifeCondition.Dead)
            {
                return BoundGoneOrDead;
            }
        }
        if (attach.WhileInside != default && !Volumes.IsInside(attach.Owner, attach.WhileInside))
        {
            return Outside;
        }
        return CheckThatItCanStart(attach.Asker, attach.Lasts);
    }

    // Why a rule can no longer start something that ends with it, or null.
    private Refusal? CheckThatItCanStart(EntityId asker, Lasts lasts)
    {
        if (lasts == Lasts.ByItself)
        {
            return null;
        }
        if (!Exists(asker))
        {
            return PartnerEnded;
        }
        SleepReasons reasons = SleepReasonsOf(asker);
        return (reasons & EndsWhatWasStarted) != SleepReasons.None || (lasts == Lasts.WhileAwake && reasons != SleepReasons.None)
            ? PartnerAsleep
            : null;
    }

    private Lifetime LifetimeOf(in Attach attach) =>
        _schema.RuleOf(attach.Parameters).GetLifetime(attach.Parameters)
            ?? (IsAction(attach.Parameters) ? Lifetime.UntilDown
                : attach.IsOfNewEntity || IsForTheDead(attach.Parameters) ? Lifetime.UntilRemoved
                : Lifetime.UntilDeath);

    private bool IsForTheDead(RuleParameters parameters) => (_schema.RuleOf(parameters).GetStaysAwakeWhile(parameters) & SleepReasons.OwnerDead) != SleepReasons.None;

    [NoAllocation]
    internal LifeCondition ConditionOf(EntityId entity) => _schema.Life?.GetCondition(Store, entity) ?? LifeCondition.Up;

    // Why the rules of an owner sleep now, unless they stay awake all the same. Those of an item set go by whether the item is worn, and by nothing else of it.
    private SleepReasons ReasonsOf(EntityId owner, bool isOfSet = false) =>
        (ConditionOf(owner) == LifeCondition.Dead ? SleepReasons.OwnerDead : SleepReasons.None)
            | (WouldBeAway(owner) ? SleepReasons.OwnerAway : SleepReasons.None)
            | (!IsItem(owner) ? SleepReasons.None : ActsFor(owner, isOfSet) == owner ? SleepReasons.NotInUse
                : ReasonsOf(ActsFor(owner, isOfSet)) | (!isOfSet && IsIdleItem(owner) ? SleepReasons.NeedFails : SleepReasons.None));

    // Why a rule sleeps now.
    private SleepReasons ReasonsFor(EntityId use)
    {
        SleepReasons reasons = OtherReasonsFor(use);
        if (!Store.Has(use, _schema.Strength))
        {
            return reasons;
        }
        // While something else keeps it asleep, and once its time is over, it remembers whether it was the strongest before.
        bool isBeaten = (reasons & ~OwnerIsGone) == SleepReasons.None && !IsOver(use)
            ? !IsStrongest(use, spared: reasons == SleepReasons.None ? SleepReasons.None : OwnerIsGone)
            : (SleepReasonsOf(use) & SleepReasons.NotStrongest) != SleepReasons.None;
        return isBeaten ? reasons | SleepReasons.NotStrongest : reasons;
    }

    private SleepReasons ReasonsFor(in Attach attach)
    {
        SleepReasons reasons = ReasonsOf(attach.Owner, IsOfStep(attach)) & ~_schema.RuleOf(attach.Parameters).GetStaysAwakeWhile(attach.Parameters);
        if (attach.GivenBy != default || (attach.Use != default && IsIdle(attach.Use)) || (attach.Parameters.While is not null && !IsRule(attach.Use)))
        {
            reasons |= SleepReasons.NeedFails;
        }
        return (IsHeld(attach.Owner) || IsHeld(ActsFor(attach.Owner, IsOfStep(attach)))) && SleepsWhileHeld(attach) ? reasons | SleepReasons.OwnerHeld : reasons;
    }

    private bool SleepsWhileHeld(EntityId use)
    {
        AttachedRule attached = Store.Get(use, _schema.Rule);
        return IsOrder(attached.Parameters) || attached.Declaration.SleepsWhileHeld(attached.Parameters);
    }

    private bool DurationCountsWhileAsleep(EntityId use)
    {
        AttachedRule attached = Store.Get(use, _schema.Rule);
        return attached.Declaration.DurationCountsWhileAsleep(attached.Parameters);
    }

    private SleepReasons SleepReasonsOf(EntityId use) =>
        Store.TryGet(use, _schema.Asleep, out SleepReasons reasons) ? reasons : SleepReasons.None;

    // Why a use of a rule ends now, or null.
    private EndReason? EndOf(EntityId use) =>
        EndOf(Store.Get(use, _schema.Lifetime), OwnerOf(use)) ?? (EndsWhileHeld(use) || (IsAwake(use) && FindStop(use) is not null) ? EndReason.Cancelled : null);

    // Why a rule with such a lifetime ends now, or null.
    private EndReason? EndOf(Lifetime lifetime, EntityId owner)
    {
        LifeCondition condition = ConditionOf(owner);
        return lifetime <= Lifetime.UntilDeath && condition == LifeCondition.Dead ? EndReason.OwnerDied
            : lifetime <= Lifetime.UntilAway && IsAway(owner) ? EndReason.OwnerLeft
            : lifetime == Lifetime.UntilDown && condition == LifeCondition.Down ? EndReason.OwnerWentDown
            : null;
    }

    private static bool IsFarewell<TCall>() =>
        typeof(TCall) == typeof(EventCall<Died>) || typeof(TCall) == typeof(EventCall<WentDown>)
            || typeof(TCall) == typeof(EventCall<Left>) || typeof(TCall) == typeof(EventCall<FellAsleep>);

    // Whoever is told that it will end or sleep cannot start what it would have to hear from again. In reaction to anything
    // else that the same operation tells, this is often right, such as a delay that begins again at every hit.
    // What is named is joined to what is started only when it is said, so that the usual call builds no text.
    private void ThrowIfTooLate(EntityId use, string what, SleepReasons reasonsAgainst, string? named = null)
    {
        // One of a save asks for its parts before it lands.
        if (_runningOut.Contains(use) || _pending.Contains(use))
        {
            return;
        }
        EntityId owner = OwnerOf(use);
        if (EndOf(use) is null
            && (ReasonsFor(use) & reasonsAgainst) == SleepReasons.None)
        {
            return;
        }
        if (_isFarewell || Store.Has(use, _schema.Asleep))
        {
            throw new InvalidOperationException($"The rule ends or sleeps now and cannot start {Described(what, named)}.");
        }
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            string name = NameOf(use);
            string described = Described(what, named);
            RuleLog.StartedTooLate(_logger, name, use, described);
        }
    }

    private static string Described(string what, string? named) => named is null ? what : $"{what} '{named}'";

    // Who came back from the dead since they were last settled. Their amounts are compared with their maxima as they wake.
    private readonly HashSet<EntityId> _cameBack = [];

    public void NoteCameBack(EntityId owner)
    {
        _cameBack.Add(owner);
        EndBeatsOfFull(owner);
    }

    private void Settle(EntityId owner)
    {
        if (!Exists(owner))
        {
            _returning.Remove(owner);
            _toReclaim.Remove(owner);
            _pieces?.ToReclaim.Remove(owner);
            _cameBack.Remove(owner);
            return;
        }
        List<EntityId> uses = OwnerRules.Of(owner) ?? _none;
        List<EntityId> changed = RentList();
        List<EntityId> woken = RentList();
        TakeSwitched(_switchedOff, owner, changed);
        TakeSwitched(_switchedOn, owner, woken);
        // Those who are dead or away keep their amounts until they are back. Being held cuts them at once.
        bool isOnlyHeld = ReasonsOf(owner) == SleepReasons.None && !HasOneForGoneOwner(uses);
        if (!_holdsCuts)
        {
            _maxima.Clear();
        }
        for (int index = 0; isOnlyHeld && index < _schema.Amounts.Count; index++)
        {
            NoteMaximum(owner, index, _schema.Amounts[index]);
            if (ActingFor.TryGetValue(owner, out EntityId wearer))
            {
                NoteMaximum(wearer, index, _schema.Amounts[index]);
            }
        }
        NoteRanks(owner);
        // All sleep before the first one is told. The rules that do not mind being held come first, since they may hold the owner.
        foreach (EntityId use in uses)
        {
            if (Exists(use) && !SleepsWhileHeld(use))
            {
                Settle(use, owner, changed, woken);
            }
        }
        foreach (EntityId use in uses)
        {
            if (Exists(use) && SleepsWhileHeld(use))
            {
                Settle(use, owner, changed, woken);
            }
        }
        _ranks.Clear();
        // A piece of an item set that is no longer in use, or is again, keeps what the rules of its set have claimed.
        (bool reclaims, bool reclaimsOfSet) = (_toReclaim.Remove(owner), _pieces?.ToReclaim.Remove(owner) == true);
        if (reclaims || reclaimsOfSet)
        {
            foreach (EntityId use in uses)
            {
                if (Exists(use) && (IsOfStep(use) ? reclaimsOfSet : reclaims))
                {
                    Reclaim(use);
                }
            }
        }
        CutToMaxima();
        changed.Sort(static (left, right) => left.Serial.CompareTo(right.Serial));
        // An order goes on before the rules that would think of something else.
        woken.Sort(_ordersFirst ??= CompareOrdersFirst);
        foreach (EntityId use in changed)
        {
            if (Exists(use))
            {
                EndStarted(use, SleepReasonsOf(use));
            }
        }
        foreach (EntityId use in changed)
        {
            // It may have been bound to one that has just ended.
            if (!Exists(use))
            {
                continue;
            }
            if (FindEnd(use) is { } now)
            {
                EndRule(use, now.Reason, now.Why);
            }
            else if (_toEnd.Remove(use, out (EndReason Reason, Refusal? Why) before))
            {
                if (_spared.Add(use))
                {
                    SettleLater(owner);
                }
                else
                {
                    EndRule(use, before.Reason, before.Why);
                }
            }
            else if (!_ending.Contains(use))
            {
                long until = NextOrder;
                FellAsleep happened = new(SleepReasonsOf(use));
                Events.Note(owner, use, happened);
                Make(use, new EventCall<FellAsleep>(happened), isLast: false);
                TellWatchers(use, new WatchedCall<FellAsleep>(use, happened), until);
            }
        }
        ReturnList(changed);
        TellCuts();
        EndBoundToDead(owner);
        if ((_cameBack.Remove(owner) | !isOnlyHeld || woken.Count > 0 || HasOverdue(owner) || _returning.Contains(owner))
            && AskForWaking(owner, woken))
        {
            return;
        }
        ReturnList(woken);
    }

    private bool HasOneForGoneOwner(List<EntityId> uses)
    {
        foreach (EntityId use in uses)
        {
            if ((SleepReasonsOf(use) & OwnerIsGone) != SleepReasons.None)
            {
                return true;
            }
        }
        return false;
    }

    private int CompareOrdersFirst(EntityId left, EntityId right)
    {
        int order = IsOrder(ParametersOf(right)).CompareTo(IsOrder(ParametersOf(left)));
        return order != 0 ? order : left.Serial.CompareTo(right.Serial);
    }

    private void Settle(EntityId use, EntityId owner, List<EntityId> changed, List<EntityId> woken)
    {
        if (FindEnd(use) is { } end)
        {
            _toEnd[use] = end;
            changed.Add(use);
            return;
        }
        SleepReasons before = SleepReasonsOf(use);
        SleepReasons now = ReasonsFor(use);
        if ((before & ~now & SleepReasons.NotStrongest) != SleepReasons.None)
        {
            SkipBeats(use);
        }
        if (now == SleepReasons.None)
        {
            if (before != now && !_runningOut.Contains(use))
            {
                Wake(use, before, woken);
                // One that fell asleep in the same operation was not told, so it need not hear that it is awake.
                if (changed.Remove(use))
                {
                    // It still has to hear what ended in between.
                    if (HasMissedEnds(use))
                    {
                        _waking[use] = SleepReasons.None;
                    }
                    else
                    {
                        _waking.Remove(use);
                    }
                }
            }
            return;
        }
        // Only death and absence put off its end.
        if ((now & OwnerIsGone) != SleepReasons.None)
        {
            _runningOut.Remove(use);
        }
        if (before == now)
        {
            return;
        }
        Store.Set(use, _schema.Asleep, now);
        NoteChangeOfRule(use);
        bool isToldLater = false;
        if (before == SleepReasons.None)
        {
            StopTimers(use);
            // Whoever was not told that it is awake need not hear that it sleeps.
            isToldLater = !_waking.Remove(use, out SleepReasons untold) || untold == SleepReasons.None;
            if (isToldLater)
            {
                changed.Add(use);
            }
        }
        AdjustDuration(use, now);
        AdjustClaims(use, now);
        // It may still wake in the same operation, and then keeps what it started.
        if (!isToldLater)
        {
            EndStarted(use, now & ~before);
        }
    }

    private (EndReason Reason, Refusal? Why)? FindEnd(EntityId use) =>
        EndOf(use) is { } reason ? (reason, reason == EndReason.Cancelled ? FindStop(use) : null) : null;

    private void EndBoundToDead(EntityId entity)
    {
        if (ConditionOf(entity) == LifeCondition.Dead)
        {
            EndBound(entity);
        }
    }

    private void EndStarted(EntityId use, SleepReasons added)
    {
        List<EntityId> started = ListSources(use, _schema.EndsWith);
        foreach (EntityId entity in started)
        {
            if ((added & EndsWhatWasStarted) != SleepReasons.None
                || (added != SleepReasons.None && Store.Has(entity, _schema.WhileAwake) && !SleepsWithItsOrder(use, entity, added)))
            {
                Ask(new RuleRequest(RuleRequestKind.Remove, entity, use) { Reason = EndReason.Cancelled });
            }
        }
        ReturnList(started);
        if ((added & SleepReasons.NotStrongest) != SleepReasons.None && ComesBetween(use))
        {
            EndStartedBehind(use);
        }
    }

    private bool SleepsWithItsOrder(EntityId order, EntityId started, SleepReasons added) =>
        added is SleepReasons.OwnerHeld or SleepReasons.NotStrongest
        && Store.TryGet(started, _schema.Rule, out AttachedRule attached)
        && attached.Declaration.IsPartOfOrder
        && (added == SleepReasons.OwnerHeld || IsBehindOneBetween(order));

    private bool ComesBetween(EntityId use) => Store.TryGet(use, _schema.Rule, out AttachedRule attached) && attached.Parameters is IComesBetween { ComesBetween: true };

    private bool IsBehindOneBetween(EntityId order)
    {
        if (StackOf(order) is not { IsLine: true } stack)
        {
            return false;
        }
        List<EntityId> line = RentList();
        FindStack(OwnerOf(order), stack, line);
        bool isBehind = line.Count > 0 && line[0] != order && ComesBetween(line[0]);
        ReturnList(line);
        return isBehind;
    }

    // Those behind it slept already, so nothing else tells them that another order is in front now.
    private void EndStartedBehind(EntityId between)
    {
        if (StackOf(between) is not { IsLine: true } stack)
        {
            return;
        }
        List<EntityId> line = RentList();
        FindStack(OwnerOf(between), stack, line);
        foreach (EntityId order in line)
        {
            if (order != between && !ComesBetween(order) && !IsAwake(order))
            {
                EndStarted(order, SleepReasons.NotStrongest);
            }
        }
        ReturnList(line);
    }

    private void StopTimers(EntityId use)
    {
        bool isWaiting = false;
        foreach ((ulong key, RuleTimer timer) in ListTimers(use))
        {
            Store.Replace(use, _schema.Timers, key, timer with { StoppedAt = Tick });
            isWaiting |= !timer.CountsOn;
        }
        if (isWaiting && _logger.IsEnabled(LogLevel.Debug))
        {
            string name = NameOf(use);
            RuleLog.SetAside(_logger, name, use);
        }
    }

    // Only death and absence put off the end of a duration that counts on.
    private void AdjustDuration(EntityId use, SleepReasons reasons)
    {
        if (!Store.TryGet(use, _schema.Duration, out RuleDuration duration))
        {
            return;
        }
        bool countsOn = duration.StoppedAt is null ? DurationCountsWhileAsleep(use) : duration.CountsOn;
        long? stoppedAt = countsOn && (reasons & OwnerIsGone) == SleepReasons.None ? null : duration.StoppedAt ?? Tick;
        duration = duration with { StoppedAt = stoppedAt, CountsOn = countsOn };
        Store.Set(use, _schema.Duration, duration);
    }

    // Lets a rule answer and hear again at once. What fell due meanwhile is told later, in its turn.
    private void Wake(EntityId use, SleepReasons before, List<EntityId> woken)
    {
        bool hasDuration = Store.TryGet(use, _schema.Duration, out RuleDuration duration);
        bool hasRunOut = hasDuration && duration.HasRunOut(Tick);
        if (hasRunOut)
        {
            _runningOut.Add(use);
        }
        else
        {
            Store.Clear(use, _schema.Asleep);
            NoteChangeOfRule(use);
            _waking[use] = before;
            woken.Add(use);
            if (hasDuration)
            {
                Store.Set(use, _schema.Duration, duration.Resume(Tick));
            }
            AdjustClaims(use, SleepReasons.None);
        }
        long until = hasRunOut ? duration.EndTick : Tick;
        foreach ((ulong key, RuleTimer stopped) in ListTimers(use))
        {
            RuleTimer timer = stopped.Resume(Tick);
            if (!hasRunOut)
            {
                Store.Replace(use, _schema.Timers, key, timer);
            }
            // One that stood still has missed nothing, even if it is due in the step in which the time ran out.
            if (timer.NextTick <= until && (!hasRunOut || timer.CountsOn))
            {
                _overdue.Add((use, Store.Get(use, _schema.Rule).Declaration.Timers!.IndexOf(timer.Name), key));
            }
        }
        if (hasRunOut)
        {
            _overdue.Add((use, EndOfDuration, Key: 0));
        }
    }

    // What falls due while a rule waits behind a stronger one is never told, or both would count after all. That holds for the whole
    // wait, also while it slept for another reason too. A timer that counts on keeps its rhythm.
    private void SkipBeats(EntityId use)
    {
        foreach ((ulong key, RuleTimer timer) in ListTimers(use))
        {
            // One that fell asleep in this very tick has not waited.
            if (!timer.CountsOn || timer.NextTick > Tick || timer.StoppedAt == Tick)
            {
                continue;
            }
            if (timer.IsRepeating)
            {
                Store.Replace(use, _schema.Timers, key, timer.Next(Tick, out _));
            }
            else
            {
                Store.Remove(use, _schema.Timers, key);
            }
        }
    }

    // Ends a rule on time that sleeps, but not behind a stronger one. First it hears what fell due meanwhile.
    private void RunOutAsleep(EntityId use, long endTick)
    {
        _runningOut.Add(use);
        foreach ((ulong key, RuleTimer timer) in ListTimers(use))
        {
            if (timer.CountsOn && timer.NextTick <= endTick)
            {
                _overdue.Add((use, Store.Get(use, _schema.Rule).Declaration.Timers!.IndexOf(timer.Name), key));
            }
        }
        _overdue.Add((use, EndOfDuration, Key: 0));
        AskForOverdue(OwnerOf(use), _depth + 1);
        _asked.AddRange(_wakeRequests);
        _wakeRequests.Clear();
    }

    private List<(ulong Key, RuleTimer Timer)> ListTimers(EntityId use)
    {
        _timers.Clear();
        foreach (ListEntry<RuleTimer> entry in Store.Entries(use, _schema.Timers))
        {
            _timers.Add((entry.Key, entry.Value));
        }
        return _timers;
    }

    // First all are told that they are awake, then what fell due, then what ran out ends. Each lands by itself, with all that it
    // leads to, and the owner may die on the way.
    // Returns whether the request to wake keeps the list, which goes back once the request has landed.
    private bool AskForWaking(EntityId owner, List<EntityId> woken)
    {
        // A rule that stays awake for one reason can wake while the other rules of its owner sleep on.
        int depth = _depth + 1;
        if (ReasonsOf(owner) != SleepReasons.None && woken.Count == 0 && !HasOverdue(owner))
        {
            AskToCompareConditions(owner, depth);
            return false;
        }
        _wakeRequests.Add(new RuleRequest(RuleRequestKind.Wake, owner, default) { Woken = woken, Depth = depth });
        AskForOverdue(owner, depth);
        AskToCompareConditions(owner, depth);
        return true;
    }

    private void AskForOverdue(EntityId owner, int depth)
    {
        _overdue.Sort(static (left, right) =>
        {
            int order = (left.Index == EndOfDuration).CompareTo(right.Index == EndOfDuration);
            order = order != 0 ? order : left.Use.Serial.CompareTo(right.Use.Serial);
            return order != 0 ? order : left.Index.CompareTo(right.Index);
        });
        foreach ((EntityId use, int index, ulong key) in _overdue)
        {
            // Those of others wait until their own owner is settled.
            if (OwnerOf(use) != owner)
            {
                continue;
            }
            RuleRequestKind kind = index == EndOfDuration ? RuleRequestKind.RunOut : RuleRequestKind.OverdueTimer;
            _wakeRequests.Add(new RuleRequest(kind, use, use) { Timer = key, Depth = depth });
        }
        for (int index = _overdue.Count - 1; index >= 0; index--)
        {
            if (OwnerOf(_overdue[index].Use) == owner)
            {
                _overdue.RemoveAt(index);
            }
        }
    }

    private bool HasOverdue(EntityId owner)
    {
        foreach ((EntityId use, _, _) in _overdue)
        {
            if (OwnerOf(use) == owner)
            {
                return true;
            }
        }
        return false;
    }

    private void AskToCompareConditions(EntityId owner, int depth)
    {
        // One that waits already comes after all that is asked for now.
        if (_returning.Contains(owner) && _comparing.Add(owner))
        {
            _wakeRequests.Add(new RuleRequest(RuleRequestKind.CompareConditions, owner, default) { Depth = depth });
        }
    }

    private void LandWake(in RuleRequest request)
    {
        // The maximum may have fallen while nobody compared it.
        if (Exists(request.Entity) && ReasonsOf(request.Entity) == SleepReasons.None)
        {
            for (int index = 0; index < _schema.Amounts.Count; index++)
            {
                if (Store.Has(request.Entity, _schema.Amounts[index].State))
                {
                    _maxima.Add((request.Entity, index, double.PositiveInfinity));
                }
            }
            CutToMaxima();
        }
        foreach (EntityId use in request.Woken!)
        {
            if (!_waking.Remove(use, out SleepReasons reasons))
            {
                continue;
            }
            bool isNew = Store.Has(use, _schema.NeverAwake);
            if (((isNew ? CheckTurn(use) : null) ?? FindStop(use)) is { } refusal)
            {
                EndRule(use, isNew ? EndReason.Failed : EndReason.Cancelled, refusal);
                continue;
            }
            TellMissedEnds(use);
            TellAwake(use, reasons);
            TellLosses(use);
        }
        ReturnList(request.Woken!);
        TellCuts();
    }

    // One that is awake for the first time hears that it was attached.
    private void TellAwake(EntityId use, SleepReasons before)
    {
        if (Store.Clear(use, _schema.NeverAwake))
        {
            Events.Note(OwnerOf(use), use, new Awoke(before));
            Call(use, new EventCall<Attached>(default));
        }
        else if (before != SleepReasons.None)
        {
            TellRule(use, new Awoke(before));
        }
    }

    private void LandOverdueTimer(in RuleRequest request)
    {
        EntityId use = request.Entity;
        bool isRunningOut = _runningOut.Contains(use);
        if ((isRunningOut || IsAwake(use)) && Store.TryGet(use, _schema.Timers, request.Timer, out RuleTimer timer))
        {
            int index = Store.Get(use, _schema.Rule).Declaration.Timers!.IndexOf(timer.Name);
            RunTimer(use, index, request.Timer, isRunningOut ? Store.Get(use, _schema.Duration).EndTick : Tick);
        }
    }
}
