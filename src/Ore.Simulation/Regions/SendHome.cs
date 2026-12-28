// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>Asks the regions to take somebody back into their level, who is removed right after this. The level makes them again with all that they have.</summary>
/// <param name="World">The world itself.</param>
/// <param name="Who">Somebody whom a level places.</param>
internal readonly record struct SendHome(EntityId World, EntityId Who);

internal sealed class SendHomeOperation(ListKind<DefinitionId> freed) : Operation<SendHome, SendHome>
{
    private readonly ListKind<DefinitionId> _freed = freed;

    protected internal override void Describe(in SendHome request, OperationScope scope)
    {
        scope.AddTarget(request.World);
        scope.AddTarget(request.Who);
        scope.AllowChange(request.World, _freed);
    }

    protected internal override Refusal? Check(in SendHome request, WorldView world) =>
        WorldRegions.HasHome(world, request.Who) ? null : Refusal.Mistake("no level places them");

    protected internal override SendHome Resolve(in SendHome request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in SendHome outcome) => false;

    protected internal override void Apply(in SendHome request, in SendHome outcome, OperationChanges changes)
    {
        WorldView world = changes.World;
        world.TryGetName(request.Who, out DefinitionId name);
        List<DefinitionId> freed = [];
        world.GetList(request.World, _freed, freed);
        if (freed.Remove(name))
        {
            changes.SetList(request.World, _freed, [.. freed]);
            WorldRegions.NoteFreed(world, freed);
        }
        WorldRegions.NoteSentHome(world, request.Who, name);
    }

    protected internal override void Tell(in SendHome request, in SendHome outcome, OperationEvents events) => events.Tell(outcome);
}
