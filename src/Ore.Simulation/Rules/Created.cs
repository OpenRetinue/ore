// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>A new entity has landed, as the answer to <see cref="RuleContext.Create(NewEntity, Lasts, out EntityId)"/>.</summary>
/// <param name="Entity">The new one. It can be gone again already, such as an item that filled a pile or became an amount.</param>
public readonly record struct Created(EntityId Entity);

/// <summary>Lands behind a new entity and what that led to, and says what became of it.</summary>
internal sealed class CreatedOperation : Operation<Created, Created>
{
    protected internal override void Describe(in Created request, OperationScope scope)
    {
    }

    protected internal override Refusal? Check(in Created request, WorldView world) => world.TakeRefusalOfNew(request.Entity);

    protected internal override Created Resolve(in Created request, OperationRolls rolls) => request;

    protected internal override bool CanBeReplaced(in Created outcome) => false;

    protected internal override void Apply(in Created request, in Created outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in Created request, in Created outcome, OperationEvents events)
    {
    }
}
