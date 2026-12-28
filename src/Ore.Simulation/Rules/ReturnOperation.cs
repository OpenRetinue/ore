// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;

namespace Ore.Simulation.Rules;

internal sealed class ReturnOperation : Operation<ReturnToWorld, Returned>
{
    private static readonly Refusal NotAway = new("it is not away") { Kind = new("ore:not-away") };
    private static readonly Refusal HolderAway = new("what holds it is away") { Kind = new("ore:away") };

    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in ReturnToWorld request, OperationScope scope) => scope.AddTarget(request.Entity);

    protected internal override Refusal? Check(in ReturnToWorld request, WorldView world) =>
        world.IsGroup(request.Entity) ? Refusal.Mistake("a group is back when one of its members is")
            : !world.IsAway(request.Entity) ? NotAway
            : world.IsHeldAway(request.Entity) ? HolderAway
            : request.Within is not { } within ? null
            : within >= 0 && float.IsFinite(within) ? world.FindRoomToReturn(request.Entity, within, out _)
            : Refusal.Mistake("nobody can stand within {Number} m", number: within);

    protected internal override Returned Resolve(in ReturnToWorld request, OperationRolls rolls)
    {
        NavigationPlace? place = null;
        if (request.Within is { } within && rolls.World.FindRoomToReturn(request.Entity, within, out place) is { } refusal)
        {
            throw new InvalidOperationException(refusal.Reason);
        }
        return new(request.Entity) { NewPlace = place };
    }

    protected internal override bool CanBeReplaced(in Returned outcome) => false;

    protected internal override void Apply(in ReturnToWorld request, in Returned outcome, OperationChanges changes)
    {
        if (outcome.NewPlace is { } place)
        {
            changes.SetDown(request.Entity, place);
        }
        changes.SetAway(request.Entity, isAway: false);
    }

    protected internal override void Tell(in ReturnToWorld request, in Returned outcome, OperationEvents events) => events.Tell(outcome);
}
