// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Groups;

internal sealed class SetLeaderOperation(LinkKind setLeader) : Operation<SetLeader, LeaderSet>
{
    private static readonly Refusal NotMember = new("they are not a member") { Kind = new("ore:not-member") };

    private readonly LinkKind _setLeader = setLeader;

    protected internal override void Describe(in SetLeader request, OperationScope scope)
    {
        scope.AddTarget(request.Group);
        scope.AllowChange(request.Group, _setLeader);
    }

    protected internal override Refusal? Check(in SetLeader request, WorldView world) =>
        !world.IsGroup(request.Group) ? Refusal.Mistake("it is not a group")
            : request.Who != default && (!world.TryGetGroup(request.Who, out EntityId group) || group != request.Group)
                ? NotMember
            : null;

    protected internal override LeaderSet Resolve(in SetLeader request, OperationRolls rolls) => new(request.Group, request.Who);

    protected internal override bool CanBeReplaced(in LeaderSet outcome) => false;

    protected internal override void Apply(in SetLeader request, in LeaderSet outcome, OperationChanges changes)
    {
        if (outcome.Who == default)
        {
            changes.Clear(outcome.Group, _setLeader);
        }
        else
        {
            changes.Link(outcome.Group, _setLeader, outcome.Who);
        }
        changes.FindLeader(outcome.Group);
    }

    protected internal override void Tell(in SetLeader request, in LeaderSet outcome, OperationEvents events) => events.Tell(outcome);
}
