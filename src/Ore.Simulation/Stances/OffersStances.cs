// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Groups;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Stances;

/// <summary>Lets a group have one of these stances at a time, which <see cref="GroupStances.Set"/> changes. Content calls it <c>stances:offered</c>.</summary>
/// <param name="Of">The stances. The group begins with the first.</param>
public sealed record OffersStances(IReadOnlyList<DefinitionReference<StanceDefinition>> Of) : RuleParameters;

internal sealed class OffersStancesRule(GroupStances stances) : Rule<OffersStances>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<MemberJoined>, IReactTo<MemberLeft>,
    IReactTo<LeaderChanged>, IReactTo<StanceChanged>, IReactInRole<StanceChanged, AsMember>, IReactTo<AbilityCreated>
{
    internal static readonly StackId Stack = new("stances:offered");

    private readonly GroupStances _stances = stances;

    protected internal override Lifetime? GetLifetime(OffersStances parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(OffersStances parameters) => Stack;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<OffersStances> arriving) => StackAnswer.Replace;

    protected internal override string? FindFault(OffersStances parameters) => parameters.Of.Count > 0 ? null : "a group has at least one stance";

    protected internal override Refusal? Check(OffersStances parameters, EntityId owner, WorldView world) =>
        world.IsGroup(owner) ? null : Refusal.Mistake("only a group has stances");

    public void React(RuleContext rule, in Attached happened) => Settle(rule);

    public void React(RuleContext rule, in Awoke happened) => Settle(rule);

    public void React(RuleContext rule, in MemberJoined happened) => Settle(rule);

    public void React(RuleContext rule, in MemberLeft happened) => Settle(rule);

    public void React(RuleContext rule, in LeaderChanged happened) => Settle(rule);

    public void React(RuleContext rule, in StanceChanged happened) => Settle(rule);

    public void ReactInRole(RuleContext rule, in StanceChanged happened, AsMember role) => Settle(rule);

    public void React(RuleContext rule, in AbilityCreated happened) => Settle(rule);

    // Once for each change of the group, never in each step.
    [IgnoreAllocation]
    private void Settle(RuleContext rule)
    {
        WorldView world = rule.World;
        EntityId group = rule.Owner;
        OffersStances offered = Parameters(rule);
        DefinitionReference<StanceDefinition> ofGroup = _stances.FindOwn(world, group, offered) ?? offered.Of[0];
        Give(rule, group, new(group, ofGroup, StancePart.Group), [rule.Id]);
        EntityId leader = world.GetLeader(group);
        List<EntityId> members = [];
        world.FindMembers(group, members);
        foreach (EntityId member in members)
        {
            InStance given = _stances.FindOwn(world, member, offered) is { } own ? new(group, own, StancePart.Member)
                : new(group, ofGroup, member == leader ? StancePart.Leader : StancePart.Member);
            Give(rule, member, given, [rule.Id, world.GetMembership(member)]);
        }
        List<EntityId> made = [];
        Abilities.AbilityOrigins.FindMade(world, made);
        foreach (EntityId one in made)
        {
            if (members.Contains(one) || !world.TryGetBody(one, out _))
            {
                continue;
            }
            if (Abilities.AbilityOrigins.FindMakerInGroup(world, one, out EntityId its) is var first && its == group)
            {
                Give(rule, one, new(group, _stances.FindOwn(world, first, offered) ?? ofGroup, StancePart.Summoned), [rule.Id]);
            }
            else if (FindGiven(world, one, out EntityId use) is { } old && old.Group == group)
            {
                rule.End(use);
            }
        }
    }

    private static void Give(RuleContext rule, EntityId who, InStance wanted, IReadOnlyList<EntityId> boundTo)
    {
        if (FindGiven(rule.World, who, out _) != wanted)
        {
            // Two changes in one step ask for the same twice.
            rule.Attach(new Attach(who, wanted) { BoundTo = boundTo }, out _).MayBeRefused();
        }
    }

    private static InStance? FindGiven(WorldView world, EntityId who, out EntityId use)
    {
        using RentedList<EntityId> uses = new();
        world.FindStack(who, InStanceRule.Stack, uses.List);
        use = uses.List.Count > 0 ? uses.List[0] : default;
        return use == default ? null : (InStance)world.GetParameters(use);
    }
}
