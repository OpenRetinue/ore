// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Profiling;

namespace Ore.Simulation.Rules;

/// <summary>The requests for one operation that wait to land.</summary>
internal abstract class OperationRequests(string name)
{
    public string Name { get; } = name;

    /// <summary>The part of the step that landing a request of this operation is.</summary>
    public ProfilerMarker Marker { get; set; }

    public abstract void Land(RuleRunner runner, in RuleRequest request);

    /// <summary>Forgets a request that will not land.</summary>
    public abstract void Drop(int slot);
}

/// <inheritdoc/>
internal abstract class OperationRequests<TOutcome>(string name) : OperationRequests(name)
    where TOutcome : struct
{
    public abstract void SetThen(int slot, Action<RuleContext, TOutcome> handler);

    public abstract void SetIfRefused(int slot, Action<RuleContext, Refusal> handler);

    public abstract void SetThen<TState>(int slot, in TState state, Action<RuleContext, TOutcome, TState> handler);

    public abstract void SetIfRefused<TState>(int slot, in TState state, Action<RuleContext, Refusal, TState> handler);

    public abstract void SetMayBeRefused(int slot);

    public abstract void SetAnswer(int slot, RequestAnswer<TOutcome> answer);
}
