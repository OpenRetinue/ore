// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>A rule with state, which is saved. It starts as the default value.</summary>
public abstract class Rule<TParameters, TState> : Rule<TParameters>
    where TParameters : RuleParameters
    where TState : struct
{
    /// <inheritdoc cref="Rule{TParameters}.GetStrength"/>
    /// <param name="parameters">The parameters.</param>
    /// <param name="state">The state, which is the default value for a use that arrives.</param>
    protected internal virtual double? GetStrength(TParameters parameters, in TState state) => GetStrength(parameters);

    /// <summary>The form in which the state of a use lasts, if <see cref="Rule{TParameters}.IsLasting"/> says so, such as without whoever is in the world only
    /// now. By default it is the state as it is.</summary>
    /// <param name="world">Reads the state of the world.</param>
    /// <param name="rule">The use.</param>
    /// <param name="state">Its state.</param>
    protected internal virtual TState GetLasting(WorldView world, EntityId rule, in TState state) => state;

    /// <summary>The state of the use that is called.</summary>
    protected static TState State(RuleContext rule) => rule.GetState<TState>();

    /// <summary>Sets the state. If what the rule contributes to a maximum follows from it, see
    /// <see cref="IContribute{TQuestion}"/>.</summary>
    protected static void SetState(RuleContext rule, in TState state) => rule.SetState(state);

    /// <summary>The state, with what this rule used up for earlier answers to the same operation.</summary>
    protected static TState State(RuleAnswer rule) => rule.GetState<TState>();

    /// <summary>Sets the state if the operation that the rule is asked about is applied.</summary>
    protected static void SetStateIfApplied(RuleAnswer rule, in TState state) => rule.SetStateIfApplied(state);
}
