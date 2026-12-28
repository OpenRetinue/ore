// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>A handler of an outcome with the state that the request keeps for it.</summary>
internal abstract class StatedThen<TOutcome>
    where TOutcome : struct
{
    public abstract void Answer(RuleRunner runner, EntityId asker, in TOutcome outcome);

    public abstract void Free();
}

/// <inheritdoc/>
internal sealed class StatedThen<TOutcome, TState>(Stack<StatedThen<TOutcome, TState>> free) : StatedThen<TOutcome>
    where TOutcome : struct
{
    private readonly Stack<StatedThen<TOutcome, TState>> _free = free;

    public TState State { get; set; } = default!;

    public Action<RuleContext, TOutcome, TState>? Handler { get; set; }

    public override void Answer(RuleRunner runner, EntityId asker, in TOutcome outcome) => runner.Answer(asker, Handler!, outcome, State);

    public override void Free()
    {
        State = default!;
        Handler = null;
        _free.Push(this);
    }
}

/// <summary>A handler of a refusal with the state that the request keeps for it.</summary>
internal abstract class StatedIfRefused
{
    public abstract void Answer(RuleRunner runner, EntityId asker, Refusal refusal);

    public abstract void Free();
}

/// <inheritdoc/>
internal sealed class StatedIfRefused<TState>(Stack<StatedIfRefused<TState>> free) : StatedIfRefused
{
    private readonly Stack<StatedIfRefused<TState>> _free = free;

    public TState State { get; set; } = default!;

    public Action<RuleContext, Refusal, TState>? Handler { get; set; }

    public override void Answer(RuleRunner runner, EntityId asker, Refusal refusal) => runner.Answer(asker, Handler!, refusal, State);

    public override void Free()
    {
        State = default!;
        Handler = null;
        _free.Push(this);
    }
}
