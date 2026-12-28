// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Parties;

/// <summary>Gives a group a roster, so that <see cref="Roster.Recruit"/> and <see cref="Roster.Dismiss"/> work for it. Content calls it <c>roster:limits</c>.</summary>
public sealed record RosterLimits : RuleParameters
{
    /// <summary>How many members there can be, asked of the group, or null for any number. Those who are down, dead or away count. If it sinks, nobody has to go.</summary>
    public Formula? Limit { get; init; }

    /// <summary>Who cannot be dismissed, such as the hero, asked of the member as <c>owner</c>. Null for nobody.</summary>
    public Condition? Stays { get; init; }

    /// <summary>How many there can be in the reserve, asked of the group, or null for any number. With 0 there is none.</summary>
    public Formula? Reserve { get; init; }

    /// <summary>Whether everybody comes out of the reserve with full life and all other amounts as new. Otherwise only the life of whoever was down or dead is full, and all else
    /// is as they left.</summary>
    public bool Restores { get; init; }
}

internal sealed class RosterLimitsRule(Roster roster)
    : Rule<RosterLimits>, IReactTo<Attached>, IReactTo<Recruited>, IReactTo<LeaveDue>, IReactTo<RejoinDue>
{
    internal static readonly StackId Stack = new("roster:limits");

    private readonly Roster _roster = roster;

    protected internal override Lifetime? GetLifetime(RosterLimits parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(RosterLimits parameters) => Stack;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<RosterLimits> arriving) => StackAnswer.Replace;

    // Somebody can be dismissed while the whole group is on a journey.
    protected internal override SleepReasons GetStaysAwakeWhile(RosterLimits parameters) => SleepReasons.OwnerAway;

    protected internal override Refusal? Check(RosterLimits parameters, EntityId owner, WorldView world) =>
        world.IsGroup(owner) ? null : Refusal.Mistake("only a group has a roster");

    // The group may have come from a save into a world that still has who is in its reserve.
    public void React(RuleContext rule, in Attached happened) => _roster.FreeReserve(rule);

    public void React(RuleContext rule, in Recruited happened) => LetJoin(rule, _roster, happened);

    public void React(RuleContext rule, in LeaveDue happened) => LetLeave(rule, happened.Who, happened.To, into: default);

    public void React(RuleContext rule, in RejoinDue happened) => _roster.BringBack(rule, happened);

    // Once for each who joins.
    [IgnoreAllocation]
    private static void LetJoin(RuleContext rule, Roster roster, in Recruited joins)
    {
        WorldView world = rule.World;
        if (Roster.FindLeaving(world, joins.Who, out EntityId leaving) is not null)
        {
            rule.End(leaving);
        }
        if (joins.To == RosterPlace.Reserve)
        {
            LetLeave(rule, joins.Who, LeavesTo.Reserve, into: rule.Owner);
        }
        else if (!(world.TryGetGroup(joins.Who, out EntityId group) && group == rule.Owner))
        {
            roster.TakeOver(rule, joins.Who, isElsewhere: false);
            rule.Attach(new Attach(joins.Who, new Member(rule.Owner)), out _);
        }
    }

    // It is this rule that attaches it: what a talk starts belongs to the talk, and so would not wait for its end.
    [IgnoreAllocation]
    private static void LetLeave(RuleContext rule, EntityId who, LeavesTo to, EntityId into) => rule.Attach(new Attach(who, new Leaving(to, into)), out _);
}
