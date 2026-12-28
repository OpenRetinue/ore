// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Moves somebody whom a <see cref="Lift"/> holds in the air. The ground below them goes along the ground at <see cref="Lift.MoveSpeed"/>, straight towards the goal and along
/// what is in the way, and they stay above it. A new goal takes the place of the present one.</summary>
/// <remarks>They stop at the goal, as far as <see cref="Lift.MoveRange"/> allows, where the ground ends, or where something solid is in the way.</remarks>
/// <param name="Body">Who is held.</param>
/// <param name="To">Where to, on the ground.</param>
public readonly record struct MoveLifted(EntityId Body, NavigationPlace To);

/// <summary>Somebody who is held in the air is on their way to another place from now on, see <see cref="MoveLifted"/>.</summary>
/// <param name="Body">Who is held.</param>
/// <param name="To">Where they were sent, which can be farther than they come.</param>
public readonly record struct CarryBegan(EntityId Body, NavigationPlace To);

internal sealed class MoveLiftedOperation(StateKind<NavigationPlace> carriedTo) : Operation<MoveLifted, MoveLifted>
{
    public const string Name = "ore:move-lifted";

    private static readonly Refusal NoGoal = new("the goal is not finite") { IsMistake = true };
    private static readonly Refusal NotAloft = new("nothing holds them in the air") { Kind = new("ore:not-aloft") };
    private static readonly Refusal NotMovable = new("nobody can move them") { Kind = new("ore:not-movable") };

    private readonly StateKind<NavigationPlace> _carriedTo = carriedTo;

    protected internal override void Describe(in MoveLifted request, OperationScope scope)
    {
        scope.AddTarget(request.Body);
        scope.AllowChange(request.Body, _carriedTo);
    }

    protected internal override Refusal? Check(in MoveLifted request, WorldView world) =>
        !BodyBounds.IsFinite(request.To.Position) ? NoGoal
        : world.FindAloft(request.Body) is not { } aloft ? NotAloft
        : aloft.MoveSpeed > 0 ? null
        : NotMovable;

    protected internal override MoveLifted Resolve(in MoveLifted request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in MoveLifted outcome) => false;

    protected internal override void Apply(in MoveLifted request, in MoveLifted outcome, OperationChanges changes) =>
        changes.Set(request.Body, _carriedTo, request.To);

    protected internal override void Tell(in MoveLifted request, in MoveLifted outcome, OperationEvents events) =>
        events.Tell(new CarryBegan(request.Body, request.To));
}
