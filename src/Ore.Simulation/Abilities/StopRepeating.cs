// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>An order to use an ability goes on as if it had been given for one use.</summary>
/// <param name="User">Who uses it.</param>
/// <param name="Order">The order.</param>
/// <param name="IsLetGo">Whether nobody decides about it any more, as <see cref="Abilities.LetGo"/> says.</param>
internal readonly record struct StopRepeating(EntityId User, EntityId Order, bool IsLetGo = false);

internal sealed class StopRepeatingOperation(FlagKind isLast, FlagKind isLetGo) : Operation<StopRepeating, StopRepeating>
{
    private readonly FlagKind _isLast = isLast;
    private readonly FlagKind _isLetGo = isLetGo;

    protected internal override void Describe(in StopRepeating request, OperationScope scope)
    {
        scope.AddTarget(request.User);
        scope.AddTarget(request.Order);
        scope.AllowChange(request.Order, _isLast);
        scope.AllowChange(request.Order, _isLetGo);
    }

    protected internal override StopRepeating Resolve(in StopRepeating request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in StopRepeating outcome) => false;

    protected internal override void Apply(in StopRepeating request, in StopRepeating outcome, OperationChanges changes)
    {
        changes.Set(request.Order, _isLast);
        if (request.IsLetGo)
        {
            changes.Set(request.Order, _isLetGo);
        }
    }

    protected internal override void Tell(in StopRepeating request, in StopRepeating outcome, OperationEvents events) => events.Tell(outcome);
}
