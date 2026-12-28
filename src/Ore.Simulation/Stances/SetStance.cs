// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Stances;

/// <summary>Asks for a group, or one member of it, to have another stance.</summary>
/// <param name="Who">The group. Or a member, who then has this stance alone, also while they lead and whatever becomes of that of the group.</param>
/// <param name="Stance">One that the group offers, or the default for a member who goes back to that of the group.</param>
public readonly record struct SetStance(EntityId Who, DefinitionId Stance);

/// <summary>A group, or one member of it, has another stance now. The one it happened to is told.</summary>
/// <param name="Who">The group, or the member.</param>
/// <param name="Before">The stance before. For a member without one of their own it is that of the group.</param>
/// <param name="Now">The stance now, in the same way.</param>
public readonly record struct StanceChanged(EntityId Who, DefinitionId Before, DefinitionId Now);

internal sealed class SetStanceOperation(GroupStances stances, StateKind<DefinitionId> own) : Operation<SetStance, StanceChanged>
{
    private static readonly Refusal NoSuchStance = new("their group has no such stance") { Kind = new("stances:not-offered") };
    private static readonly Refusal HasIt = new("they are in this stance already") { Kind = new("ore:same-as-present") };

    private readonly GroupStances _stances = stances;
    private readonly StateKind<DefinitionId> _own = own;

    protected internal override void Describe(in SetStance request, OperationScope scope)
    {
        scope.AddTarget(request.Who);
        scope.AllowChange(request.Who, _own);
    }

    protected internal override Refusal? Check(in SetStance request, WorldView world)
    {
        if (GroupStances.FindOffered(world, request.Who) is not { } offered)
        {
            return NoSuchStance;
        }
        bool isGroup = world.IsGroup(request.Who);
        DefinitionId present = isGroup ? _stances.Find(world, request.Who)!.Id : _stances.FindOwn(world, request.Who, offered)?.Id ?? default;
        return isGroup && request.Stance == default ? Refusal.Mistake("a group always has a stance")
            : request.Stance != default && GroupStances.FindIn(offered, request.Stance) is null ? NoSuchStance
            : request.Stance == present ? HasIt
            : null;
    }

    protected internal override StanceChanged Resolve(in SetStance request, OperationRolls rolls)
    {
        DefinitionId before = _stances.Find(rolls.World, request.Who)!.Id;
        DefinitionId now = request.Stance;
        if (now == default)
        {
            now = rolls.World.TryGetGroup(request.Who, out EntityId group) ? _stances.Find(rolls.World, group)!.Id : before;
        }
        return new(request.Who, before, now);
    }

    protected internal override bool CanBeReplaced(in StanceChanged outcome) => false;

    protected internal override void Apply(in SetStance request, in StanceChanged outcome, OperationChanges changes)
    {
        if (request.Stance == default)
        {
            changes.Clear(request.Who, _own);
        }
        else
        {
            changes.Set(request.Who, _own, request.Stance);
        }
    }

    protected internal override void Tell(in SetStance request, in StanceChanged outcome, OperationEvents events) => events.Tell(outcome);
}
