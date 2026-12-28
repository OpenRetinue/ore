// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Groups;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Parties;

/// <summary>Takes its owner out of their group, or into a reserve, as soon as nothing holds them, such as a talk or a scene.</summary>
/// <param name="To">Where they go.</param>
/// <param name="Into">The group whose reserve they go into without being a member of it, or the default for a member who leaves.</param>
internal sealed record Leaving(LeavesTo To, EntityId Into = default) : RuleParameters;

internal sealed class LeavingRule(Roster roster)
    : Rule<Leaving>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<MemberLeft>
{
    internal static readonly StackId Stack = new("roster:leaving");

    private readonly Roster _roster = roster;

    protected internal override Lifetime? GetLifetime(Leaving parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(Leaving parameters) => Stack;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Leaving> arriving) => StackAnswer.Replace;

    protected internal override bool SleepsWhileHeld(Leaving parameters) => true;

    protected internal override SleepReasons GetStaysAwakeWhile(Leaving parameters) => SleepReasons.OwnerDead | SleepReasons.OwnerAway;

    public void React(RuleContext rule, in Attached happened) => Leave(rule);

    public void React(RuleContext rule, in Awoke happened) => Leave(rule);

    public void React(RuleContext rule, in MemberLeft happened)
    {
        if (happened.Who == rule.Owner && Parameters(rule).Into == default)
        {
            rule.End();
        }
    }

    // Once for each who leaves.
    [IgnoreAllocation]
    private void Leave(RuleContext rule)
    {
        WorldView world = rule.World;
        (LeavesTo to, EntityId group) = Parameters(rule);
        bool isMember = group == default;
        if (isMember && !world.TryGetGroup(rule.Owner, out group))
        {
            rule.End();
            return;
        }
        if ((isMember ? _roster.CheckLeaving(world, group, rule.Owner, to) : _roster.CheckJoining(world, group, rule.Owner, RosterPlace.Reserve)) is { } why)
        {
            // They had to wait, and something has changed meanwhile.
            rule.Inform($"They stay where they are after all: {why.Reason}.");
            rule.Fail(why);
            return;
        }
        if (to == LeavesTo.Reserve)
        {
            _roster.PutInReserve(rule, group, isMember);
            return;
        }
        if (to == LeavesTo.Home)
        {
            RegionStates regions = _roster.Setup.Regions!.States;
            rule.Request(regions.SendHome, new SendHome(world.Entity, rule.Owner));
            rule.Remove(rule.Owner);
            rule.Request(regions.KeepTakenDown, new KeepTakenDown(world.Entity));
        }
        else
        {
            rule.End(world.GetMembership(rule.Owner));
        }
        rule.Request(_roster.TellDismissed, new Dismissed(group, rule.Owner, to));
        rule.End();
    }
}
