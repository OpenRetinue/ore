// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Parties;

/// <summary>Asks for somebody to come out of the reserve of a group and join it.</summary>
/// <param name="Group">The group.</param>
/// <param name="Name">Their name, see <see cref="Roster.GetReserve"/>.</param>
/// <param name="Beside">Beside whom they appear, such as the hero.</param>
public readonly record struct Rejoin(EntityId Group, DefinitionId Name, EntityId Beside);

/// <summary>Somebody is to come out of the reserve. The group is told, and <see cref="Rejoined"/> or <see cref="RejoinFailed"/> follows in the same step.</summary>
/// <param name="Group">The group.</param>
/// <param name="Name">Their name.</param>
/// <param name="Beside">Beside whom they appear.</param>
public readonly record struct RejoinDue(EntityId Group, DefinitionId Name, EntityId Beside);

/// <summary>Somebody from the reserve is in the world again and a member of the group. The group and they are told, after <see cref="Groups.MemberJoined"/>.</summary>
/// <param name="Group">The group.</param>
/// <param name="Who">Who they are now. They have their old name, and another identifier than before.</param>
public readonly record struct Rejoined(EntityId Group, EntityId Who);

/// <summary>Somebody could not come out of the reserve, such as since there is no room, and is still in it. The group is told.</summary>
/// <param name="Group">The group.</param>
/// <param name="Name">Their name.</param>
/// <param name="Why">Why not.</param>
public readonly record struct RejoinFailed(EntityId Group, DefinitionId Name, Refusal Why);

internal sealed class RejoinOperation(Roster roster) : Operation<Rejoin, RejoinDue>
{
    private readonly Roster _roster = roster;

    protected internal override void Describe(in Rejoin request, OperationScope scope) => scope.AddTarget(request.Group);

    protected internal override Refusal? Check(in Rejoin request, WorldView world) => _roster.CheckRejoining(world, request);

    protected internal override RejoinDue Resolve(in Rejoin request, OperationRolls rolls) => new(request.Group, request.Name, request.Beside);

    protected internal override bool CanBeReplaced(in RejoinDue outcome) => false;

    protected internal override void Apply(in Rejoin request, in RejoinDue outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in Rejoin request, in RejoinDue outcome, OperationEvents events) => events.Tell(outcome);
}

internal readonly record struct LeaveReserve(EntityId Group, DefinitionId Name, EntityId Who);

internal sealed class LeaveReserveOperation(ListKind<SavedReserveEntry> reserve, ListKind<SavedNumber> numbers) : Operation<LeaveReserve, Rejoined>
{
    private readonly ListKind<SavedReserveEntry> _reserve = reserve;
    private readonly ListKind<SavedNumber> _numbers = numbers;

    protected internal override void Describe(in LeaveReserve request, OperationScope scope)
    {
        scope.AddTarget(request.Group);
        scope.AddTarget(request.Who);
        scope.AllowChange(request.Group, _reserve);
        scope.AllowChange(request.Group, _numbers);
    }

    protected internal override Refusal? Check(in LeaveReserve request, WorldView world) => null;

    protected internal override Rejoined Resolve(in LeaveReserve request, OperationRolls rolls) => new(request.Group, request.Who);

    protected internal override bool CanBeReplaced(in Rejoined outcome) => false;

    // Once for each who comes back.
    [IgnoreAllocation]
    protected internal override void Apply(in LeaveReserve request, in Rejoined outcome, OperationChanges changes)
    {
        DefinitionId name = request.Name;
        List<SavedReserveEntry> all = [];
        changes.World.GetList(request.Group, _reserve, all);
        changes.SetList(request.Group, _reserve, [.. all.Where(entry => entry.Name != name)]);
        List<SavedNumber> numbers = [];
        changes.World.GetList(request.Group, _numbers, numbers);
        changes.SetList(request.Group, _numbers, [.. numbers.Where(number => number.Who != name)]);
    }

    protected internal override void Tell(in LeaveReserve request, in Rejoined outcome, OperationEvents events) => events.Tell(outcome);
}
