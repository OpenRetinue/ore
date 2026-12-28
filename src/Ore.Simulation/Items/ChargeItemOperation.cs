// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

internal sealed class ChargeItemOperation(StateKind<double> pile) : Operation<ChargeItem, ItemCharged>
{
    private static readonly Refusal IsFull = new("the item is full") { Kind = ItemRefusals.Full };

    private static readonly Refusal HasNoUse = new("nothing in the item can be used up") { Kind = ItemRefusals.NoUse };

    private readonly StateKind<double> _pile = pile;

    protected internal override void Describe(in ChargeItem request, OperationScope scope)
    {
        scope.AddTarget(request.Item);
        scope.AllowChange(request.Item, _pile);
    }

    protected internal override Refusal? Check(in ChargeItem request, WorldView world) =>
        !world.IsItem(request.Item) ? Refusal.Mistake("it is not an item")
            : request.Amount is { } amount && !(amount > 0 && double.IsFinite(amount)) ? Refusal.Mistake("an item is charged with more than 0")
            : !world.HasUse(request.Item) ? HasNoUse
            : world.GetLeft(request.Item) >= MostIn(request.Item, world) ? IsFull
            : null;

    protected internal override ItemCharged Resolve(in ChargeItem request, OperationRolls rolls)
    {
        double left = rolls.World.GetLeft(request.Item);
        double most = MostIn(request.Item, rolls.World);
        double after = request.Amount is { } amount ? Math.Min(most, left + amount) : most;
        return new(request.Item, rolls.World.TryGetHolder(request.Item, out EntityId holder) ? holder : default, after - left, after, request.Cause);
    }

    protected internal override void Apply(in ChargeItem request, in ItemCharged outcome, OperationChanges changes) =>
        changes.TakeFromItem(request.Item, -outcome.Added, removesWhenEmpty: false);

    protected internal override void Tell(in ChargeItem request, in ItemCharged outcome, OperationEvents events)
    {
        events.Tell(outcome);
        if (outcome.Holder != default)
        {
            events.TellTaken([], default, outcome.Cause, outcome.Holder);
        }
    }

    private static double MostIn(EntityId item, WorldView world) => world.GetCount(item) * world.GetCapacity(item);
}
