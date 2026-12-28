// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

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

/// <summary>A rule that remembers nothing.</summary>
public abstract class Rule<TParameters> : Rule
    where TParameters : RuleParameters
{
    /// <summary>How many seconds a use lasts, after which it ends as finished. By default it is endless. The time is rounded to
    /// the nearest tick, and is one tick at least. If a timer of the rule is due on the last tick, or one of a rule that it attached with
    /// <see cref="Lasts.WithRule"/>, that is told first.</summary>
    protected internal virtual float GetDuration(TParameters parameters) => float.PositiveInfinity;

    /// <summary>How long a use lives at most, or null for the default: until its owner is removed for a rule that the owner is created
    /// with and for one that stays awake while its owner is dead (see <see cref="GetStaysAwakeWhile"/>),
    /// until the owner goes down for an <see cref="IAction"/>, and until the owner dies for any other.</summary>
    protected internal virtual Lifetime? GetLifetime(TParameters parameters) => null;

    /// <summary>Whether a use is kept when its region is left and when a game goes on from a waypoint, with its state and the time that it has left. By
    /// default it is not. One that content gives is there again anyway, and gets its state back if it lasts.</summary>
    protected internal virtual bool IsLasting(TParameters parameters) => false;

    /// <summary>Whether a use that content gives stays away once it has ended, when its region is left and when a game goes on from a waypoint. By default
    /// it does if it <see cref="IsLasting"/>, and otherwise it is there again.</summary>
    protected internal virtual bool StaysEnded(TParameters parameters) => IsLasting(parameters);

    /// <summary>What a use stays awake for all the same, such as the death of its owner for the rule of a corpse that bursts when it
    /// is touched. By default nothing.</summary>
    protected internal virtual SleepReasons GetStaysAwakeWhile(TParameters parameters) => SleepReasons.None;

    /// <summary>Whether the duration of a use runs on while it sleeps. If it runs out then, the use ends when its owner is back.
    /// </summary>
    protected internal virtual bool DurationCountsWhileAsleep(TParameters parameters) => false;

    /// <summary>Whether a use sleeps while something holds its owner, as <see cref="ClaimOptions.HoldsTarget"/> says. A duration that
    /// counts on still ends it on time then. What belongs to the hold stays awake, as <see cref="ClaimOptions.Orders"/> says. Orders
    /// and actions are not asked, since the kind of the hold decides about them.</summary>
    protected internal virtual bool SleepsWhileHeld(TParameters parameters) => false;

    /// <summary>What a use claims when it is attached. If one of these cannot be had, it is not attached. It has them until it ends
    /// or gives them back.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="owner">What it is attached to. For an item that somebody wears this is the wearer, and the rule claims anew when the
    /// item is put on, taken off or goes to another wearer.</param>
    protected internal virtual IEnumerable<Claim> GetClaims(TParameters parameters, EntityId owner) => [];

    /// <summary>Adds what a use claims when it is attached, as <see cref="GetClaims"/> says, to a list that the runner keeps. A rule that
    /// is attached often overrides this one instead, so that it makes no list of its own.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="owner">What it is attached to, as for <see cref="GetClaims"/>.</param>
    /// <param name="claims">Where the claims go.</param>
    protected internal virtual void AddClaims(TParameters parameters, EntityId owner, ClaimList claims)
    {
        ArgumentNullException.ThrowIfNull(claims);
        IEnumerable<Claim> found = GetClaims(parameters, owner);
        if (found is not IReadOnlyList<Claim> list)
        {
            AddAll(found, claims);
            return;
        }
        for (int index = 0; index < list.Count; index++)
        {
            claims.Add(list[index]);
        }
    }

    // A rule that is attached often overrides AddClaims, so only a rare one gets here.
    [IgnoreAllocation]
    private static void AddAll(IEnumerable<Claim> found, ClaimList claims)
    {
        foreach (Claim claim in found)
        {
            claims.Add(claim);
        }
    }

    /// <summary>Why a use cannot begin, or null for the default, such as for an order whose target is gone. It is asked before a use is
    /// attached, and one in a line is asked again when its turn comes. If it is refused then, it ends as failed, and the rule that
    /// attached it is told.</summary>
    protected internal virtual Refusal? Check(TParameters parameters, EntityId owner, WorldView world) => null;

    /// <summary>Why a use can never begin, or null, asked in place of <see cref="Check"/> for one that is placed <see cref="Placing.AsStep"/> behind others. What those before it can change, such
    /// as where the owner stands and what they have left, is left to <see cref="Check"/> when its turn comes. By default it asks that already now.</summary>
    protected internal virtual Refusal? CheckAhead(TParameters parameters, EntityId owner, WorldView world) => Check(parameters, owner, world);

    /// <summary>Whether a use that has failed had only lost its target, such as one that somebody else has killed. In a line it is then left out, and the steps after it go on. One that failed as
    /// <see cref="Refusal.Gone"/> is not asked. By default it is false.</summary>
    protected internal virtual bool HasLostTarget(TParameters parameters, EntityId owner, WorldView world) => false;

    /// <summary>What is wrong with the numbers and names of parameters, which needs no world, or null. It is asked when content gives the
    /// rule, so that a mistake is a problem when the content loads, and again before a use is attached, where it is a mistake. What needs
    /// the world is for <see cref="Check"/>.</summary>
    protected internal virtual string? FindFault(TParameters parameters) => null;

    /// <summary>The kinds of claims on its owner that stop a use, such as silenced for a spell. While there is one, a use is refused,
    /// and one that is awake ends as cancelled, or as failed if its turn has only come. One that sleeps ends only if there is
    /// still one when it wakes. <see cref="Refusal.Reason"/> names the kind. What belongs to whatever claims
    /// it is not stopped, as with a hold, see <see cref="ClaimOptions.Orders"/>.</summary>
    protected internal virtual IEnumerable<ClaimKind> GetStoppedBy(TParameters parameters) => [];

    /// <summary>The stack that a use belongs to, or null for the default, which is to stand by itself.</summary>
    protected internal virtual StackId? GetStack(TParameters parameters) => null;

    /// <summary>What happens when a use arrives where another one of its stack is already. The arriving rule is asked once for each of
    /// these, in the order of attachment. Once it keeps or renews one, nothing is replaced and no further one is asked. One that has
    /// asked to end, or whose time ran out while it slept, is left out. It is also asked when somebody only wants to know, as with
    /// <see cref="WorldView.Check(in Attach)"/>. In a line only the present one is met, and by none that arrives at the end. With
    /// <see cref="Placing.AtEndOrReplace"/> all that wait are met, and not the present one.</summary>
    protected internal virtual StackAnswer Meet(PresentRule present, in ArrivingRule<TParameters> arriving) => StackAnswer.KeepBoth;

    /// <summary>Whether another order of its line goes on beside this one, such as a clip beside a talk. By default none does. It is asked when either of
    /// the two arrives, wherever it is placed unless at the end, and the answer holds for as long as both are there. This one stays the present one, the other
    /// comes right after it in the line, and both are awake. Whatever puts this one to sleep or takes its place does so to both. When one of them ends, the
    /// other goes on. There is room for one, so the next takes its place.</summary>
    /// <param name="parameters">The parameters of this one.</param>
    /// <param name="use">This one, or the default if it is the one that arrives.</param>
    /// <param name="other">The parameters of the other one.</param>
    /// <param name="giver">Who gave the other one, as <see cref="WorldView.GetOrderGiver(EntityId)"/> says.</param>
    /// <param name="world">Reads the world.</param>
    protected internal virtual bool LeavesRoomFor(TParameters parameters, EntityId use, RuleParameters other, EntityId giver, WorldView world) => false;

    /// <summary>How strong a use is in its stack, or null for the default, which is not to compete. Of those in a stack that have a
    /// strength and that nothing else keeps asleep, only the strongest is awake, and at equal strength the one that was there before.
    /// This is asked for when a use is attached and when it is renewed.</summary>
    protected internal virtual double? GetStrength(TParameters parameters) => null;

    /// <summary>The parameters of the use that is called.</summary>
    protected static TParameters Parameters(RuleContext rule) => (TParameters)rule.Parameters;

    /// <summary>The parameters of the use that is asked.</summary>
    protected static TParameters Parameters(RuleAnswer rule) => (TParameters)rule.Parameters;
}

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
