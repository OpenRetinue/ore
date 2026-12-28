// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Defeats;

/// <summary>How groups stand, and the way back of one that is defeated.</summary>
public sealed class GroupDefeats
{
    private readonly StateKind<DefeatStage> _stage;

    internal GroupDefeats(StateKind<DefeatStage> stage)
    {
        _stage = stage;
        Change = new ChangeDefeatOperation(this, stage);
    }

    /// <summary>Takes a group to its next stage.</summary>
    public Operation<ChangeDefeat, DefeatChanged> Change { get; }

    /// <summary>How a group stands. One that cannot be defeated stands.</summary>
    public DefeatStage GetStage(WorldView world, EntityId group)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.TryGet(group, _stage, out DefeatStage stage) ? stage : DefeatStage.Standing;
    }
}

internal sealed class ChangeDefeatOperation(GroupDefeats defeats, StateKind<DefeatStage> stage) : Operation<ChangeDefeat, DefeatChanged>
{
    private static readonly Refusal OtherStage = new("the group is at another stage") { Kind = new("groups:other-stage") };

    private readonly GroupDefeats _defeats = defeats;
    private readonly StateKind<DefeatStage> _stage = stage;

    protected internal override void Describe(in ChangeDefeat request, OperationScope scope)
    {
        scope.AddTarget(request.Group);
        scope.AllowChange(request.Group, _stage);
    }

    protected internal override Refusal? Check(in ChangeDefeat request, WorldView world) =>
        !CanBeDefeatedRule.IsOn(world, request.Group) ? Refusal.Mistake("only a group with 'groups:defeat' has such stages")
            : request.Life is { } life && (request.To != DefeatStage.Returning || !(life > 0 && life <= 1))
                ? Refusal.Mistake("the life is a share above 0 and at most 1, for members who return")
            : Follows(_defeats.GetStage(world, request.Group), request.To) ? null
            : OtherStage;

    protected internal override DefeatChanged Resolve(in ChangeDefeat request, OperationRolls rolls) =>
        new(request.Group, _defeats.GetStage(rolls.World, request.Group), request.To) { Life = request.Life };

    protected internal override bool CanBeReplaced(in DefeatChanged outcome) => false;

    protected internal override void Apply(in ChangeDefeat request, in DefeatChanged outcome, OperationChanges changes) => changes.Set(outcome.Group, _stage, outcome.Now);

    protected internal override void Tell(in ChangeDefeat request, in DefeatChanged outcome, OperationEvents events) => events.Tell(outcome);

    private static bool Follows(DefeatStage now, DefeatStage next) => (now, next) is (DefeatStage.Standing, DefeatStage.Falling)
        or (DefeatStage.Falling, DefeatStage.Standing or DefeatStage.Defeated)
        or (DefeatStage.Defeated, DefeatStage.Returning)
        or (DefeatStage.Returning, DefeatStage.Standing);
}
