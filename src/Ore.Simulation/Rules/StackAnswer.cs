// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>What an arriving rule does about one that is in its stack already.</summary>
public readonly record struct StackAnswer
{
    /// <summary>Both run side by side. This is the default.</summary>
    public static StackAnswer KeepBoth => default;

    /// <summary>The arriving rule takes the place of the present one, which ends as replaced. It starts anew, so a poison that strikes
    /// each second and is replaced more often never strikes. What both claim does not stop in between, so a rule can also have
    /// its states as rules that replace each other in one stack, each with its own timers and claims. That rule attaches each of them,
    /// with <see cref="Lasts.WithRule"/>, or the next one would end with the one before.</summary>
    public static StackAnswer Replace { get; } = new() { Kind = StackAnswerKind.Replace };

    /// <summary>A state that the present rule gets if it is renewed, such as a count. It has to be of the type that this rule has.
    /// </summary>
    public object? State { get; init; }

    /// <summary>Whether the present rule gets the source of the arriving one, and the ability that it comes from, if it is renewed. If it was bound to its old source, it
    /// is bound to the new one then. Without a source of the arriving one, nothing changes.</summary>
    public bool TakesSource { get; init; }

    /// <summary>Whether a renewal also reaches the rules that the present one has attached to its owner with <see cref="Lasts.WithRule"/>. They get its source,
    /// are told <see cref="Renewed"/> after it, and what they contribute is worked out anew, since it may follow from its state.</summary>
    public bool ReachesStarted { get; init; }

    internal StackAnswerKind Kind { get; private init; }

    internal Refusal? Refusal { get; private init; }

    internal float TimeLeft { get; private init; }

    internal RuleParameters? Parameters { get; private init; }

    /// <summary>Nothing is attached, and whoever asked for it is told why.</summary>
    public static StackAnswer KeepPresent(Refusal refusal)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        return new() { Kind = StackAnswerKind.KeepPresent, Refusal = refusal };
    }

    /// <summary>Nothing is attached, and the present rule goes on with its timers and its claims. It is told <see cref="Renewed"/>.
    /// Its parameters never change. <see cref="ReplaceWith"/> is for that. The end of the present rule is told to whoever attached that
    /// one, so a group that gave the arriving order does not hear <see cref="StartedRuleEnded"/>.</summary>
    /// <param name="timeLeft">The seconds that it has left from now on, or infinity.</param>
    /// <exception cref="ArgumentOutOfRangeException">It is not a number, or not more than 0.</exception>
    public static StackAnswer Renew(float timeLeft) =>
        timeLeft > 0
            ? new() { Kind = StackAnswerKind.Renew, TimeLeft = timeLeft }
            : throw new ArgumentOutOfRangeException(nameof(timeLeft), timeLeft, "What is renewed needs time left.");

    /// <summary>As <see cref="Replace"/>, with other parameters for the arriving rule, such as from both together.</summary>
    /// <param name="parameters">Parameters of the arriving rule, with the same stack.</param>
    public static StackAnswer ReplaceWith(RuleParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return new() { Kind = StackAnswerKind.Replace, Parameters = parameters };
    }
}

internal enum StackAnswerKind
{
    KeepBoth,
    KeepPresent,
    Renew,
    Replace,
}
