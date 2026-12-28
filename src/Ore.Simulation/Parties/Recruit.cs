// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Parties;

/// <summary>Asks for somebody to join a group with a roster. For a member who is about to leave, it takes that back.</summary>
/// <param name="Group">The group.</param>
/// <param name="Who">Who joins. They leave the group that they are in.</param>
/// <param name="To">Whether they join the group, or go into its reserve as soon as nothing holds them, such as a talk or a scene.</param>
public readonly record struct Recruit(EntityId Group, EntityId Who, RosterPlace To = RosterPlace.Party);

/// <summary>Somebody joins a group with a roster. The group and whoever joins are told, and <see cref="Groups.MemberJoined"/> follows in the same step. For the reserve,
/// <see cref="EnteredReserve"/> follows once nothing holds them.</summary>
/// <param name="Group">The group.</param>
/// <param name="Who">Who joins.</param>
/// <param name="To">Whether they join the group or its reserve.</param>
public readonly record struct Recruited(EntityId Group, EntityId Who, RosterPlace To = RosterPlace.Party);

internal sealed class RecruitOperation(Roster roster) : Operation<Recruit, Recruited>
{
    private static readonly Refusal GoesAlready = new("they are about to go there already") { Kind = new("ore:same-as-present") };

    private readonly Roster _roster = roster;

    protected internal override void Describe(in Recruit request, OperationScope scope)
    {
        scope.AddTarget(request.Group);
        scope.AddTarget(request.Who);
    }

    protected internal override Refusal? Check(in Recruit request, WorldView world) =>
        _roster.CheckJoining(world, request.Group, request.Who, request.To)
            ?? (request.To == RosterPlace.Reserve && Roster.TryGetLeaving(world, request.Who, out LeavesTo present) && present == LeavesTo.Reserve ? GoesAlready : null);

    protected internal override Recruited Resolve(in Recruit request, OperationRolls rolls) => new(request.Group, request.Who, request.To);

    protected internal override bool CanBeReplaced(in Recruited outcome) => false;

    protected internal override void Apply(in Recruit request, in Recruited outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in Recruit request, in Recruited outcome, OperationEvents events) => events.Tell(outcome);
}
