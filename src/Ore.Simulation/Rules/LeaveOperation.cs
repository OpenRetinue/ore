// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

internal sealed class LeaveOperation : Operation<LeaveWorld, Left>
{
    private static readonly Refusal AwayAlready = new("it is away already") { Kind = new("ore:away") };

    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in LeaveWorld request, OperationScope scope) => scope.AddTarget(request.Entity);

    protected internal override Refusal? Check(in LeaveWorld request, WorldView world) =>
        world.IsGroup(request.Entity) ? Refusal.Mistake("a group is away when all its members are") :
        world.IsRule(request.Entity) || world.IsWorld(request.Entity)
            ? Refusal.Mistake("neither a rule nor the world can leave")
            : world.IsAway(request.Entity) && (request.StaysInVolumes || !world.StaysInVolumes(request.Entity)) ? AwayAlready : null;

    protected internal override Left Resolve(in LeaveWorld request, OperationRolls rolls) => new(request.Entity) { StaysInVolumes = request.StaysInVolumes, KeepsBonds = request.KeepsBonds };

    protected internal override bool CanBeReplaced(in Left outcome) => false;

    protected internal override void Apply(in LeaveWorld request, in Left outcome, OperationChanges changes) =>
        changes.SetAway(request.Entity, isAway: true, request.StaysInVolumes, request.KeepsBonds);

    protected internal override void Tell(in LeaveWorld request, in Left outcome, OperationEvents events) => events.Tell(outcome);
}
