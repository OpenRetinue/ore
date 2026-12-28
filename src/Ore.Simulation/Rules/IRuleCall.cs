// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>One call of a rule. A structure, so that a call allocates nothing.</summary>
internal interface IRuleCall
{
    /// <summary>The interface that a rule answers this call with, or null when every rule is called.</summary>
    static abstract Type? Kind { get; }

    /// <summary>Calls the rule, if it wants this call.</summary>
    void Make(Rule rule, RuleContext context);
}

internal readonly struct EventCall<TEvent>(TEvent happened) : IRuleCall
    where TEvent : struct
{
    public static Type? Kind => typeof(IReactTo<TEvent>);

    public void Make(Rule rule, RuleContext context) => (rule as IReactTo<TEvent>)?.React(context, happened);
}

internal readonly struct RoleCall<TEvent, TRole>(TEvent happened, TRole role = default) : IRuleCall
    where TEvent : struct
    where TRole : struct, IRole
{
    public static Type? Kind => typeof(IReactInRole<TEvent, TRole>);

    public void Make(Rule rule, RuleContext context) =>
        (rule as IReactInRole<TEvent, TRole>)?.ReactInRole(context, happened, role);
}

internal readonly struct WatchedCall<TEvent>(EntityId watched, TEvent happened) : IRuleCall
    where TEvent : struct
{
    public static Type? Kind => typeof(IReactToWatched<TEvent>);

    public void Make(Rule rule, RuleContext context) =>
        (rule as IReactToWatched<TEvent>)?.ReactToWatched(context, watched, happened);
}

internal readonly struct WatchedRoleCall<TEvent, TRole>(EntityId watched, TEvent happened, TRole role = default) : IRuleCall
    where TEvent : struct
    where TRole : struct, IRole
{
    public static Type? Kind => typeof(IReactToWatched<TEvent, TRole>);

    public void Make(Rule rule, RuleContext context) =>
        (rule as IReactToWatched<TEvent, TRole>)?.ReactToWatched(context, watched, happened, role);
}

internal readonly struct TimerCall(RuleTimers timers, int index, int times) : IRuleCall
{
    public static Type? Kind => null;

    public void Make(Rule rule, RuleContext context) => timers.Tell(rule, context, index, times);
}

internal readonly struct StepCall : IRuleCall
{
    public static Type? Kind => null;

    public void Make(Rule rule, RuleContext context) => ((IRunEachStep)rule).Run(context);
}

/// <summary>The answer to something the rule asked for.</summary>
internal readonly struct AnswerCall<TAnswer>(Action<RuleContext, TAnswer> handler, TAnswer answer) : IRuleCall
{
    public static Type? Kind => null;

    public void Make(Rule rule, RuleContext context) => handler(context, answer);
}

internal readonly struct AnswerCall<TAnswer, TState>(Action<RuleContext, TAnswer, TState> handler, TAnswer answer, TState state) : IRuleCall
{
    public static Type? Kind => null;

    public void Make(Rule rule, RuleContext context) => handler(context, answer, state);
}
