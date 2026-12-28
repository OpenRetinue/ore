// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Simulation.Profiling;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <inheritdoc/>
internal sealed class OperationRequests<TRequest, TOutcome>(string name, Operation<TRequest, TOutcome> operation)
    : OperationRequests<TOutcome>(name)
    where TRequest : struct
    where TOutcome : struct
{
    // The places are used again, so that asking allocates nothing.
    private readonly List<Waiting> _waiting = [];
    private readonly Stack<int> _free = new();
    private readonly Dictionary<Type, object> _freeStated = [];

    // The rules that replaced the outcome that is landing.
    private readonly List<(EntityId Use, OutcomeReplaced<TOutcome> Replaced)> _replaced = [];

    public int Add(in TRequest request)
    {
        Waiting waiting = new() { Request = request };
        if (_free.TryPop(out int slot))
        {
            _waiting[slot] = waiting;
            return slot;
        }
        _waiting.Add(waiting);
        return _waiting.Count - 1;
    }

    public override void SetThen(int slot, Action<RuleContext, TOutcome> handler)
    {
        ref Waiting waiting = ref At(slot);
        waiting.StatedThen?.Free();
        waiting.StatedThen = null;
        waiting.Then = handler;
    }

    public override void SetIfRefused(int slot, Action<RuleContext, Refusal> handler)
    {
        ref Waiting waiting = ref At(slot);
        waiting.StatedIfRefused?.Free();
        waiting.StatedIfRefused = null;
        waiting.IfRefused = handler;
    }

    public override void SetThen<TState>(int slot, in TState state, Action<RuleContext, TOutcome, TState> handler)
    {
        Stack<StatedThen<TOutcome, TState>> free = FreeOf<StatedThen<TOutcome, TState>>();
        StatedThen<TOutcome, TState> stated = free.TryPop(out StatedThen<TOutcome, TState>? kept) ? kept : new(free);
        stated.State = state;
        stated.Handler = handler;
        ref Waiting waiting = ref At(slot);
        waiting.StatedThen?.Free();
        waiting.StatedThen = stated;
        waiting.Then = null;
    }

    public override void SetIfRefused<TState>(int slot, in TState state, Action<RuleContext, Refusal, TState> handler)
    {
        Stack<StatedIfRefused<TState>> free = FreeOf<StatedIfRefused<TState>>();
        StatedIfRefused<TState> stated = free.TryPop(out StatedIfRefused<TState>? kept) ? kept : new(free);
        stated.State = state;
        stated.Handler = handler;
        ref Waiting waiting = ref At(slot);
        waiting.StatedIfRefused?.Free();
        waiting.StatedIfRefused = stated;
        waiting.IfRefused = null;
    }

    // One stack of free holders for each type of state, made the first time and kept.
    private Stack<T> FreeOf<T>()
    {
        if (!_freeStated.TryGetValue(typeof(T), out object? free))
        {
            _freeStated.Add(typeof(T), free = new Stack<T>());
        }
        return (Stack<T>)free;
    }

    public override void SetMayBeRefused(int slot) => At(slot).MayBeRefused = true;

    public override void SetAnswer(int slot, RequestAnswer<TOutcome> answer) => At(slot).Answer = answer;

    public override void Drop(int slot)
    {
        if (At(slot).Answer is { } answer)
        {
            answer.Refusal = Refusal.Dropped;
        }
        Release(At(slot));
        Free(slot);
    }

    private void Free(int slot)
    {
        _waiting[slot] = default;
        _free.Push(slot);
    }

    /// <summary>Describes a request, and returns why it is refused, or null.</summary>
    public Refusal? Check(RuleRunner runner, Participants participants, in TRequest request) => Check(runner, participants, request, out _);

    private Refusal? Check(RuleRunner runner, Participants participants, in TRequest request, out bool isByRule)
    {
        isByRule = false;
        Describe(participants, request);
        if ((runner.SomethingIsGone(participants) ? Refusal.Gone : operation.Check(request, runner.View)) is { } refusal)
        {
            return refusal;
        }
        Refusal? byRule = runner.Questions.AskToRefuse(participants, request);
        isByRule = byRule is not null;
        return byRule;
    }

    public void Describe(Participants participants, in TRequest request)
    {
        participants.Begin(Name);
        operation.Describe(request, new OperationScope(participants));
    }

    public override void Land(RuleRunner runner, in RuleRequest request)
    {
        using ProfilerScope scope = Marker.Begin();
        Waiting waiting = _waiting[request.Slot];
        Free(request.Slot);
        Participants participants = runner.Landing;
        TOutcome outcome = default;
        Refusal? refusal;
        bool isByRule = false;
        _replaced.Clear();
        runner.Questions.Begin();
        try
        {
            bool saidWhy = runner.SaysWhy;
            runner.SaysWhy = runner.AlwaysSaysWhy || !waiting.MayBeRefused || waiting.Answer is not null || waiting.IfRefused is not null
                || waiting.StatedIfRefused is not null;
            try
            {
                refusal = Check(runner, participants, waiting.Request, out isByRule);
            }
            finally
            {
                runner.SaysWhy = saidWhy;
            }
            if (refusal is null)
            {
                outcome = operation.Resolve(waiting.Request, new OperationRolls(runner.View, runner.Random));
                if (operation.CanBeReplaced(outcome))
                {
                    outcome = runner.Questions.Replace(participants, outcome, _replaced);
                }
                outcome = operation.Conclude(waiting.Request, outcome, runner.View);
            }
        }
        catch (Exception error)
        {
            runner.ReportFailure(request, error);
            if (runner.ThrowsOnError)
            {
                throw;
            }
            refusal = Refusal.Failed;
        }
        if (refusal is not null)
        {
            runner.Questions.Drop();
            runner.DropNew(request.Entity);
            runner.DropParts(request);
            if (waiting.Answer is not null)
            {
                waiting.Answer.Refusal = refusal;
            }
            else if (waiting.IfRefused is not null)
            {
                runner.Answer(request.Asker, waiting.IfRefused, refusal);
            }
            else if (waiting.StatedIfRefused is not null)
            {
                waiting.StatedIfRefused.Answer(runner, request.Asker, refusal);
            }
            else if (!waiting.MayBeRefused && refusal != Refusal.Failed)
            {
                runner.LogRefusal(request, refusal.Reason, operation.IsOftenRefused && !refusal.IsMistake);
            }
            Release(waiting);
            if (isByRule)
            {
                operation.TellRefusedByRule(waiting.Request, refusal, new OperationEvents(runner));
            }
            return;
        }
        runner.Questions.Apply();
        operation.Apply(waiting.Request, outcome, new OperationChanges(runner, participants));
        runner.DropParts(request);
        if (waiting.Answer is not null)
        {
            waiting.Answer.Outcome = outcome;
        }
        if (waiting.Then is not null)
        {
            runner.Answer(request.Asker, waiting.Then, outcome);
        }
        else if (waiting.StatedThen is not null)
        {
            waiting.StatedThen.Answer(runner, request.Asker, outcome);
        }
        Release(waiting);
        foreach ((EntityId use, OutcomeReplaced<TOutcome> replaced) in _replaced)
        {
            runner.TellRule(use, replaced);
        }
        operation.Tell(waiting.Request, outcome, new OperationEvents(runner));
        runner.TellAmountChanges();
        participants.CheckThatChangesWereTold();
    }

    private ref Waiting At(int slot) => ref CollectionsMarshal.AsSpan(_waiting)[slot];

    private static void Release(in Waiting waiting)
    {
        waiting.StatedThen?.Free();
        waiting.StatedIfRefused?.Free();
    }

    private struct Waiting
    {
        public TRequest Request;
        public Action<RuleContext, TOutcome>? Then;
        public Action<RuleContext, Refusal>? IfRefused;
        public StatedThen<TOutcome>? StatedThen;
        public StatedIfRefused? StatedIfRefused;
        public bool MayBeRefused;
        public RequestAnswer<TOutcome>? Answer;
    }
}
