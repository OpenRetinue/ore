// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Parties;

/// <summary>Where somebody goes who leaves a group.</summary>
public enum LeavesTo
{
    /// <summary>Nowhere: they stay in the world where they stand.</summary>
    World,

    /// <summary>To the place where their level has them, with all that they have. They belong to the level again.</summary>
    Home,

    /// <summary>Into the reserve of the group, with all that they have. They are not in the world until they <see cref="Roster.Rejoin"/>.</summary>
    Reserve,
}

/// <summary>Asks for a member to leave their group, which has a roster. While something holds them, such as a talk or a scene, they are still a member and leave right after it,
/// see <see cref="Roster.TryGetLeaving"/>. Another one meanwhile takes the place of this one.</summary>
/// <param name="Group">The group.</param>
/// <param name="Who">Who leaves.</param>
/// <param name="To">Where they go.</param>
public readonly record struct Dismiss(EntityId Group, EntityId Who, LeavesTo To = LeavesTo.World);

/// <summary>A member is to leave their group, now or as soon as nothing holds them. The group and the member are told.</summary>
/// <param name="Group">The group.</param>
/// <param name="Who">Who leaves.</param>
/// <param name="To">Where they go.</param>
public readonly record struct LeaveDue(EntityId Group, EntityId Who, LeavesTo To);

/// <summary>Somebody who was dismissed has left. The group is told, after <see cref="Groups.MemberLeft"/>.</summary>
/// <param name="Group">The group.</param>
/// <param name="Who">Who has left. Whoever went home or into the reserve is not in the world any more.</param>
/// <param name="To">Where they went.</param>
public readonly record struct Dismissed(EntityId Group, EntityId Who, LeavesTo To);

internal sealed class DismissOperation(Roster roster) : Operation<Dismiss, LeaveDue>
{
    private static readonly Refusal LeavesAlready = new("they are about to leave already") { Kind = new("ore:same-as-present") };

    private readonly Roster _roster = roster;

    protected internal override void Describe(in Dismiss request, OperationScope scope)
    {
        scope.AddTarget(request.Group);
        scope.AddTarget(request.Who);
    }

    protected internal override Refusal? Check(in Dismiss request, WorldView world) =>
        _roster.CheckLeaving(world, request.Group, request.Who, request.To)
            ?? (Roster.TryGetLeaving(world, request.Who, out LeavesTo present) && present == request.To ? LeavesAlready : null);

    protected internal override LeaveDue Resolve(in Dismiss request, OperationRolls rolls) => new(request.Group, request.Who, request.To);

    protected internal override bool CanBeReplaced(in LeaveDue outcome) => false;

    protected internal override void Apply(in Dismiss request, in LeaveDue outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in Dismiss request, in LeaveDue outcome, OperationEvents events) => events.Tell(outcome);
}
