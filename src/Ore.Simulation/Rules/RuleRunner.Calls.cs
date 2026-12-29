// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Profiling;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Tells rules what happened, and makes the calls of rules.</content>
internal sealed partial class RuleRunner
{
    private const int RuleCallSlots = 4;

    // Those whom the rule that is called passes the event on to, while it may.
    private readonly List<EntityId> _passedOn = [];
    private bool _mayPassOn;

    /// <summary>Tells what happened to an entity, also when the operation does not name it as a part of it.</summary>
    public void TellWhoeverTakesPart<TEvent>(EntityId target, in TEvent happened)
        where TEvent : struct
    {
        long until = _nextOrder;
        Events.Note(target, rule: default, happened);
        TellOwner(target, new EventCall<TEvent>(happened));
        TellOthers(target, happened);
        TellWatchers(target, new WatchedCall<TEvent>(target, happened), until);
        TellWatchersInRoles(target, happened, until);
    }

    /// <summary>Tells what happened to every target of the operation that is landing. Nothing can land in between, so nobody
    /// is added to those who hear of it.</summary>
    public void Tell<TEvent>(in TEvent happened)
        where TEvent : struct
    {
        long until = _nextOrder;
        foreach (EntityId target in Landing.Targets)
        {
            Events.Note(target, rule: default, happened);
            TellOwner(target, new EventCall<TEvent>(happened), tellsTargets: true);
        }
        TellOthers(target: default, happened);
        foreach (EntityId target in Landing.Targets)
        {
            TellWatchers(target, new WatchedCall<TEvent>(target, happened), until);
        }
        TellWatchersInRoles(target: default, happened, until);
    }

    /// <summary>Tells what happened to one of those who take part.</summary>
    public void Tell<TEvent>(EntityId target, in TEvent happened)
        where TEvent : struct
    {
        if (!Landing.TakesPart(target))
        {
            throw new ArgumentException($"{target} does not take part in '{Landing.Operation}'.", nameof(target));
        }
        TellWhoeverTakesPart(target, happened);
    }

    // Without a target it has happened to all of them.
    internal void TellOthers<TEvent>(EntityId target, in TEvent happened)
        where TEvent : struct
    {
        TellOwner(Landing.Source, new RoleCall<TEvent, AsSource>(happened));
        TellOwner(Landing.Means, new RoleCall<TEvent, AsMeans>(happened));
        foreach (EntityId place in Landing.Places)
        {
            TellOwner(place, new RoleCall<TEvent, AsPlace>(happened));
        }
        foreach ((EntityId who, EntityId group) in Landing.Members)
        {
            if (target == default || who == target)
            {
                TellOwner(group, new RoleCall<TEvent, AsMember>(happened, new(who)));
            }
        }
        TellOwner(_world, new RoleCall<TEvent, AsPlace>(happened));
    }

    internal void TellOwner<TCall>(EntityId owner, TCall call, bool tellsTargets = false)
        where TCall : struct, IRuleCall
    {
        Landing.NoteTold(owner);
        if (!CanBeHeard<TCall>())
        {
            return;
        }
        CallRulesOf(owner, call);
        foreach (EntityId item in ItemsActing(owner))
        {
            // One that is a target itself is told as such.
            if (!tellsTargets || !Landing.Targets.Contains(item))
            {
                CallRulesOf(item, call, ActsOnlyForItsSet(item));
            }
        }
    }

    // Of most events many forms are heard by no rule of the game, and then nobody who takes part needs a search.
    private bool CanBeHeard<TCall>()
        where TCall : struct, IRuleCall => TCall.Kind is not { } kind || Kinds.HasAny(kind);

    private void CallRulesOf<TCall>(EntityId owner, TCall call, bool onlyOfStep = false)
        where TCall : struct, IRuleCall
    {
        List<EntityId>? uses = TCall.Kind is { } kind ? OwnerRules.Of(owner, kind) : OwnerRules.Of(owner);
        foreach (EntityId use in uses ?? _none)
        {
            if (!onlyOfStep || IsOfStep(use))
            {
                CallAndPassOn(use, call);
            }
        }
    }

    /// <summary>Tells an owner that is back what happened while it was away, but for those of its rules that stay awake then and have heard it.</summary>
    internal void TellWhatWasMissed<TCall>(EntityId owner, TCall call)
        where TCall : struct, IRuleCall
    {
        Landing.NoteTold(owner);
        TellThoseWhoSlept(owner, call);
        foreach (EntityId item in ItemsActing(owner))
        {
            TellThoseWhoSlept(item, call, ActsOnlyForItsSet(item));
        }
    }

    private void TellThoseWhoSlept<TCall>(EntityId owner, TCall call, bool onlyOfStep = false)
        where TCall : struct, IRuleCall
    {
        foreach (EntityId use in OwnerRules.Of(owner, TCall.Kind!) ?? _none)
        {
            AttachedRule attached = Store.Get(use, _schema.Rule);
            if ((attached.Declaration.GetStaysAwakeWhile(attached.Parameters) & SleepReasons.OwnerAway) == 0 && (!onlyOfStep || IsOfStep(use)))
            {
                CallAndPassOn(use, call);
            }
        }
    }

    /// <summary>Tells something to one use of a rule alone. The game hears it even if the rule sleeps.</summary>
    public void TellRule<TEvent>(EntityId use, in TEvent happened)
        where TEvent : struct
    {
        Events.Note(OwnerOf(use), use, happened);
        Call(use, new EventCall<TEvent>(happened));
    }

    /// <summary>Whether a rule can be asked something. One that has asked to end answers only for what it asked for itself.
    /// </summary>
    public bool MayAnswer(EntityId use) =>
        Exists(use)
            && (IsAskedAsIf(use) ? WouldBeAwake(use)
                : CountedOwner != default && CountsFor(use, CountedOwner) ? CountsForOwner(use)
                : !Store.Has(use, _schema.Asleep))
            && (!_ending.Contains(use) || use == OnBehalfOf)
            && use != _hasItsTurn;

    private bool IsAskedAsIf(EntityId use) => (_asIf is not null && IsItem(OwnerOf(use))) || IsJudged(use);

    private bool CountsFor(EntityId use, EntityId counted) =>
        OwnerOf(use) is var owner && (owner == counted || ((IsOfStep(use) ? TryGetActingFor(owner, out EntityId wearer) : TryGetWearer(owner, out wearer)) && wearer == counted));

    private bool WouldBeAwake(EntityId use)
    {
        if (_judged is null || CountedOwner != default || Store.Has(use, _schema.Strength))
        {
            return IsFreeToWake(use, SleepReasons.None);
        }
        // Between the questions of a judgement only what counts changes.
        if (IsIdle(use) || (IsIdleItem(OwnerOf(use)) && !IsOfStep(use)))
        {
            return false;
        }
        if (!_judged.IsFreeToWake.TryGetValue(use, out bool isFree))
        {
            _judged.IsFreeToWake[use] = isFree = IsFreeToWake(use, SleepReasons.NeedFails);
        }
        return isFree;
    }

    private bool IsFreeToWake(EntityId use, SleepReasons apartFrom)
    {
        SleepReasons spared = CountedOwner != default && CountsFor(use, CountedOwner) ? OwnerIsGone : SleepReasons.None;
        return (ReasonsFor(use) & ~(spared | apartFrom)) == SleepReasons.None && !IsOver(use);
    }

    /// <summary>Gives a rule the answer to what it asked for, also when it has ended since.</summary>
    public void Answer<TAnswer>(EntityId use, Action<RuleContext, TAnswer> handler, TAnswer answer) =>
        Make(use, new AnswerCall<TAnswer>(handler, answer), isLast: !Exists(use));

    public void Answer<TAnswer, TState>(EntityId use, Action<RuleContext, TAnswer, TState> handler, TAnswer answer, TState state) =>
        Make(use, new AnswerCall<TAnswer, TState>(handler, answer, state), isLast: !Exists(use));

    public void PassOn(EntityId rule)
    {
        if (!_mayPassOn)
        {
            throw new InvalidOperationException("A rule passes on only an event that its owner takes part in or that it watches, and not one that was passed on to it.");
        }
        _passedOn.Add(rule);
    }

    /// <summary>Tells an event to one of the rules that hear it, and then to those whom it passes the event on to.</summary>
    private void CallAndPassOn<TCall>(EntityId use, TCall call)
        where TCall : struct, IRuleCall
    {
        _mayPassOn = true;
        try
        {
            Call(use, call);
            _mayPassOn = false;
            foreach (EntityId other in _passedOn)
            {
                Call(other, call);
            }
        }
        finally
        {
            _mayPassOn = false;
            _passedOn.Clear();
        }
    }

    private void Call<TCall>(EntityId use, TCall call)
        where TCall : struct, IRuleCall
    {
        if (Exists(use) && !Store.Has(use, _schema.Asleep) && !_ending.Contains(use))
        {
            Make(use, call, isLast: false);
        }
    }

    private static PartGroup PartGroupOf(int slot) => slot switch
    {
        0 => PartGroup.RuleStep,
        1 => PartGroup.RuleTimer,
        2 => PartGroup.RuleEvent,
        _ => PartGroup.RuleLifecycle,
    };

    private static int SlotOf<TCall>()
        where TCall : struct, IRuleCall =>
        typeof(TCall) == typeof(StepCall) ? 0
        : typeof(TCall) == typeof(TimerCall) ? 1
        : typeof(TCall) == typeof(EventCall<Attached>) || typeof(TCall) == typeof(EventCall<StartedRuleEnded>) || typeof(TCall) == typeof(EventCall<StartedRuleDone>) ? 3
        : 2;

    private void Make<TCall>(EntityId use, TCall call, bool isLast)
        where TCall : struct, IRuleCall
    {
        AttachedRule attached = Store.Get(use, _schema.Rule);
        int before = _asked.Count;
        EntityId outer = OnBehalfOf;
        OnBehalfOf = use;
        _isLastCall = isLast;
        _isFarewell = IsFarewell<TCall>();
        _endsAfterCall = false;
        _failure = null;
        try
        {
            using ProfilerScope scope = _ruleMarkers[(attached.Declaration.Index * RuleCallSlots) + SlotOf<TCall>()].Begin();
            call.Make(attached.Declaration.Rule, new RuleContext(this, use, OwnerOf(use), attached));
        }
        catch (Exception error)
        {
            DropAskedSince(before);
            _endsAfterCall = attached.Declaration.Rule.EndsWhenItThrows;
            _failure = _endsAfterCall ? FailureOf(error) : null;
            if (_mayPassOn)
            {
                _passedOn.Clear();
            }
            ReportFailure(attached.Declaration.Name, use, error);
            if (ThrowsOnError)
            {
                throw;
            }
        }
        OnBehalfOf = outer;
        AskedChanges.Clear();
        _askedFacts.Clear();
        _isLastCall = false;
        _isFarewell = false;
        if (_endsAfterCall && !isLast && _ending.Add(use))
        {
            EndReason reason = _failure is null ? EndReason.Finished : EndReason.Failed;
            Ask(new RuleRequest(RuleRequestKind.End, use, use) { Reason = reason, Why = _failure });
        }
    }

    // Made only when a call has thrown.
    [IgnoreAllocation]
    private static Refusal FailureOf(Exception error) => Refusal.Failed with { Reason = error.Message };
}
