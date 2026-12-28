// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>
/// A game's own rule. It says what it reacts to through interfaces such as <see cref="IReactTo{TEvent}"/>. One object
/// serves every use of the rule, so it has no fields that change: what a use remembers is its state.
/// </summary>
/// <remarks>An exception in a call of a rule is reported, and what the call has asked for is dropped. What it has set in its state and its timers stays.
/// A rule that somebody waits for says <see cref="EndsWhenItThrows"/>, so that they hear of it. One that lives on, such as a trigger, writes its state
/// and starts its timers before it asks anything of the game, so that the next call finds it whole.</remarks>
[NoAllocation]
public abstract class Rule
{
    private protected Rule()
    {
    }

    /// <summary>Whether the rule wants to be told of an event for which it has an <see cref="IReactTo{TEvent}"/> or an <see cref="IReactInRole{TEvent, TRole}"/>. Asked for the first world, and the answer counts for all
    /// worlds of the game. So nobody looks for those whom an event concerns if nothing in the content needs it.</summary>
    /// <param name="happened">The type of the event.</param>
    protected internal virtual bool Hears(Type happened) => true;

    /// <summary>Whether a use ends when a call of it throws: an event, a timer, a step or the answer to what it has asked for. By default it goes on. It ends as
    /// <see cref="EndReason.Failed"/> with <see cref="Refusal.Failed"/> and the message of the exception, so whoever attached it hears
    /// <see cref="StartedRuleEnded"/>. What has landed before stays as it is, such as a cost that was paid.</summary>
    /// <remarks>It is for what somebody waits for, such as an order. A rule with an entity of its own removes that in its reaction to <see cref="Ended"/>. An
    /// exception in that reaction, or in the answer to a question, ends nothing. With <see cref="World.ThrowsOnRuleError"/> the exception leaves the step
    /// instead.</remarks>
    protected internal virtual bool EndsWhenItThrows => false;
}
