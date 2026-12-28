// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Formations;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <content>Reads groups, their formations and sides.</content>
public sealed partial class WorldView
{
    /// <summary>Whether an entity is a group, as <see cref="NewEntity.IsGroup"/> says.</summary>
    public bool IsGroup(EntityId entity) => _runner.IsGroup(entity);

    /// <summary>Finds the group that somebody is a member of, and returns false if there is none.</summary>
    public bool TryGetGroup(EntityId who, out EntityId group) => _runner.TryGetGroup(who, out group);

    /// <summary>The rule that makes somebody a member of their group, to bind something to it, or the default.</summary>
    public EntityId GetMembership(EntityId who) => _runner.MembershipOf(who);

    /// <summary>Who leads a group, or the default for nobody. Who leads in place of somebody who cannot is found twice in each step: before
    /// the rules of <see cref="StepPhase.Decisions"/> have their turns, and at its end. Until then this may be somebody who is
    /// down, dead or away, and it stays so while the whole group is away.</summary>
    public EntityId GetLeader(EntityId group) => _runner.LeaderOf(group);

    /// <summary>Finds the members of a group, also those who are down, dead or away.</summary>
    /// <param name="group">The group.</param>
    /// <param name="found">Gets the members in place of what it has, the one that joined first before the others.</param>
    [NoAllocation]
    public void FindMembers(EntityId group, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.FindMembers(group, found);
    }

    /// <summary>Where somebody has to stand in the <see cref="Formation"/> of their group, such as to tell how far from it they are.
    /// </summary>
    /// <returns>Whether they have a place. The leader has none, and nobody has one without a leader.</returns>
    public bool TryGetFormationPlace(EntityId who, out NavigationPlace place)
    {
        place = default;
        if (!TryGetGroup(who, out EntityId group))
        {
            return false;
        }
        using RentedList<EntityId> found = new();
        FindStack(group, new StackId(FormationRule.Name), found.List);
        foreach (EntityId use in found.List)
        {
            if (IsAwake(use) && TryGetState(use, out FormationState state) && state.Followers is { } followers)
            {
                for (int index = 0; index < followers.Count; index++)
                {
                    if (followers[index].Who.Target == who)
                    {
                        place = followers[index].Place;
                        return true;
                    }
                }
            }
        }
        return false;
    }

    /// <summary>For whose side somebody counts: whoever controls them by <see cref="Groups.Controlled"/>, or they themselves. If the controller is controlled too, it is whoever controls
    /// that one. The functions of a game that compare sides, such as <c>IsHostile</c> of the brains, ask it for both.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change such a claim in this call.</exception>
    public EntityId GetSideOf(EntityId who) => _runner.GetSideOf(who);

    /// <summary>Whether a condition is that of <see cref="Groups.Controlled"/>, so that whoever hears of its begin or end looks anew who is a friend.</summary>
    public bool IsControl(ClaimKind kind) => _runner.IsControl(kind);
}
