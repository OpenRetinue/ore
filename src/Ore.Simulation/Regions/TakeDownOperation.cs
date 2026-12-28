// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <param name="Who">What the regions remove right after this.</param>
/// <param name="At">The time of the world when they asked for it, in seconds.</param>
/// <param name="Reason">Why they remove it.</param>
internal readonly record struct TakeDown(EntityId Who, double At, DepartureReason Reason);

/// <param name="World">The world itself.</param>
internal readonly record struct KeepTakenDown(EntityId World);

// It lands with the removal, so that the record has what else was asked for in the same step.
internal sealed class TakeDownOperation : Operation<TakeDown, TakeDown>
{
    protected internal override void Describe(in TakeDown request, OperationScope scope) => scope.AddTarget(request.Who);

    protected internal override TakeDown Resolve(in TakeDown request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in TakeDown outcome) => false;

    protected internal override void Apply(in TakeDown request, in TakeDown outcome, OperationChanges changes) => WorldRegions.NoteRemoval(changes.World, request);

    protected internal override void Tell(in TakeDown request, in TakeDown outcome, OperationEvents events)
    {
    }
}

// It lands after all that the regions remove and make in a step, since all records are written at once, and what is there again needs none.
internal sealed class KeepTakenDownOperation : Operation<KeepTakenDown, KeepTakenDown>
{
    protected internal override void Describe(in KeepTakenDown request, OperationScope scope) => scope.AddTarget(request.World);

    protected internal override KeepTakenDown Resolve(in KeepTakenDown request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in KeepTakenDown outcome) => false;

    protected internal override void Apply(in KeepTakenDown request, in KeepTakenDown outcome, OperationChanges changes) => WorldRegions.KeepRemoved(changes.World);

    protected internal override void Tell(in KeepTakenDown request, in KeepTakenDown outcome, OperationEvents events)
    {
    }
}
