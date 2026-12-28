// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Lands when all that was asked for before it, and all that others did about that, is done.</summary>
internal readonly record struct EffectTurn(EntityId World);

/// <summary>Changes and tells nothing. The effect that waits for it is done in the answer.</summary>
internal sealed class EffectTurnOperation : Operation<EffectTurn, EffectTurn>
{
    protected internal override void Describe(in EffectTurn request, OperationScope scope) => scope.AddTarget(request.World);

    protected internal override EffectTurn Resolve(in EffectTurn request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in EffectTurn outcome) => false;

    protected internal override void Apply(in EffectTurn request, in EffectTurn outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in EffectTurn request, in EffectTurn outcome, OperationEvents events)
    {
    }
}
