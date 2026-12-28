// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What was on offer and of no use goes back into the item. An item that is empty after that is gone, unless it stays.</summary>
internal readonly record struct ReturnUnused(EntityId User, DefinitionId Ability, ItemInUse Item);

internal sealed class ReturnUnusedOperation(Abilities abilities) : Operation<ReturnUnused, double>
{
    private readonly Abilities _abilities = abilities;

    protected internal override void Describe(in ReturnUnused request, OperationScope scope) => scope.AddTarget(request.Item.Item);

    protected internal override double Resolve(in ReturnUnused request, OperationRolls rolls) => request.Item.Offered * (1 - request.Item.Share);

    protected internal override void Apply(in ReturnUnused request, in double outcome, OperationChanges changes) =>
        changes.TakeFromItem(request.Item.Item, -outcome, removesWhenEmpty: !_abilities.StaysWhenEmpty(changes.World, request.Item.Item));

    protected internal override void Tell(in ReturnUnused request, in double outcome, OperationEvents events) =>
        events.TellTaken([], request.User, request.Ability, request.Item.Holder);
}

/// <summary>An amount is about to be given with an item, so that it can be told afterwards how much arrived.</summary>
internal readonly record struct AmountNoted(EntityId Who, Amount Amount);
