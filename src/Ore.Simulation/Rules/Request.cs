// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>
/// Something that a rule has asked for, to say what to do with the answer. One of the two handlers runs in the same step,
/// also when the rule has ended by then. It can then start nothing that it would have to hear from. None of them runs for a
/// request that was dropped because of an error.
/// </summary>
/// <remarks>A handler that uses a variable from around it allocates memory each time. The outcome, the state and the
/// parameters of the rule can be had without one.</remarks>
public readonly ref struct Request<TOutcome>
    where TOutcome : struct
{
    private readonly OperationRequests<TOutcome> _requests;
    private readonly int _slot;

    internal Request(OperationRequests<TOutcome> requests, int slot)
    {
        _requests = requests;
        _slot = slot;
    }

    /// <summary>Runs when the operation has landed, before anyone else is told.</summary>
    public Request<TOutcome> Then(Action<RuleContext, TOutcome> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _requests.SetThen(_slot, handler);
        return this;
    }

    /// <summary>Runs when the operation was refused, which the log then leaves out. A request that is dropped, since more was asked for than may land at once
    /// (<see cref="Refusal.Dropped"/>), runs neither this nor <see cref="Then(Action{RuleContext, TOutcome})"/>.</summary>
    public Request<TOutcome> IfRefused(Action<RuleContext, Refusal> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _requests.SetIfRefused(_slot, handler);
        return this;
    }

    /// <summary>Runs when the operation has landed, before anyone else is told, with a state that the request keeps until then. A
    /// static handler that takes what it needs from the state allocates nothing, as in
    /// <c>.Then((target, amount), static (rule, outcome, state) => ...)</c>. It replaces a handler set before.</summary>
    /// <param name="state">What the handler needs, such as a tuple of values.</param>
    /// <param name="handler">The handler.</param>
    public Request<TOutcome> Then<TState>(in TState state, Action<RuleContext, TOutcome, TState> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _requests.SetThen(_slot, state, handler);
        return this;
    }

    /// <summary>Runs when the operation was refused, which the log then leaves out, with a state that the request keeps until then,
    /// as <see cref="Then{TState}"/> does. It replaces a handler set before, and does not run for a request that is dropped.</summary>
    /// <param name="state">What the handler needs.</param>
    /// <param name="handler">The handler.</param>
    public Request<TOutcome> IfRefused<TState>(in TState state, Action<RuleContext, Refusal, TState> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        _requests.SetIfRefused(_slot, state, handler);
        return this;
    }

    internal void AnswerTo(RequestAnswer<TOutcome> answer) => _requests.SetAnswer(_slot, answer);

    /// <summary>Says that a refusal is nothing unusual, so that the log leaves it out.</summary>
    public Request<TOutcome> MayBeRefused()
    {
        _requests.SetMayBeRefused(_slot);
        return this;
    }
}
