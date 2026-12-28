// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Formations;

/// <summary>Asks for the <see cref="Formation"/> of a group to face a direction whenever its leader is on no <see cref="Movement.Walk"/>, such as towards the enemy. It stays so until
/// another one is asked for, also for a formation that takes the place of this one.</summary>
/// <param name="Group">The group.</param>
/// <param name="Facing">The angle in radians, or null to turn only as the leader goes.</param>
public readonly record struct FaceFormation(EntityId Group, float? Facing);

/// <summary>The formation of a group faces another direction from now on while its leader stands. The group is told.</summary>
/// <param name="Group">The group.</param>
/// <param name="Before">The angle before in radians, or null.</param>
/// <param name="Now">The angle now, or null.</param>
public readonly record struct FormationFaced(EntityId Group, float? Before, float? Now);

internal sealed class FaceFormationOperation(StateKind<float> facing) : Operation<FaceFormation, FormationFaced>
{
    public const string Name = "ore:face-formation";

    private readonly StateKind<float> _facing = facing;

    protected internal override void Describe(in FaceFormation request, OperationScope scope)
    {
        scope.AddTarget(request.Group);
        scope.AllowChange(request.Group, _facing);
    }

    protected internal override Refusal? Check(in FaceFormation request, WorldView world) =>
        !world.IsGroup(request.Group) ? Refusal.Mistake("only a group has a formation")
            : request.Facing is { } facing && !float.IsFinite(facing) ? Refusal.Mistake("{Number} is no direction", number: facing)
            : null;

    protected internal override FormationFaced Resolve(in FaceFormation request, OperationRolls rolls) =>
        new(request.Group, rolls.World.TryGet(request.Group, _facing, out float before) ? before : null, request.Facing);

    protected internal override bool CanBeReplaced(in FormationFaced outcome) => false;

    protected internal override void Apply(in FaceFormation request, in FormationFaced outcome, OperationChanges changes)
    {
        if (outcome.Before == outcome.Now)
        {
            return;
        }
        if (request.Facing is { } facing)
        {
            changes.Set(request.Group, _facing, facing);
        }
        else
        {
            changes.Clear(request.Group, _facing);
        }
    }

    protected internal override void Tell(in FaceFormation request, in FormationFaced outcome, OperationEvents events)
    {
        if (outcome.Before != outcome.Now)
        {
            events.Tell(outcome);
        }
    }
}
