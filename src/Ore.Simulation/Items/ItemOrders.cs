// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>The orders of a player for items, for <see cref="PlayerOrders"/>.</summary>
public static class ItemOrders
{
    /// <summary>To go to an item on the ground and pick it up. The game has to have <see cref="PickUpRules.AddPickingUp"/>.</summary>
    public static OrderKind<PickUpOrder> PickUp { get; } = new PickUpOrders();

    /// <summary>To walk up to somebody and give them an item. The game has to have <see cref="HandOverRules.AddHandingOver"/>.</summary>
    public static OrderKind<HandOverOrder> HandOver { get; } = new HandOverOrders();

    /// <summary>To move items at once, such as in a window. Whoever is told is who does it, in place of <see cref="MoveItems.By"/>.</summary>
    public static OrderKind<MoveItems> Move { get; } = new MoveItemsOrders();
}

/// <summary>Sends somebody to an item to pick it up by a <see cref="PickUp"/>, see <see cref="ItemOrders.PickUp"/>.</summary>
/// <param name="Item">What to pick up.</param>
/// <param name="Speed">How fast to walk there, in metres per second.</param>
public readonly record struct PickUpOrder(EntityId Item, float Speed)
{
    /// <inheritdoc cref="WalkOrder.IsAdded"/>
    public bool IsAdded { get; init; }
}

/// <summary>Sends somebody to somebody else to give them an item by a <see cref="HandOver"/>, see <see cref="ItemOrders.HandOver"/>.</summary>
/// <param name="Item">What to give.</param>
/// <param name="To">Who gets it.</param>
/// <param name="Speed">How fast to walk there, in metres per second.</param>
/// <param name="Count">How many of a pile, or null for all.</param>
public readonly record struct HandOverOrder(EntityId Item, EntityId To, float Speed, int? Count = null)
{
    /// <inheritdoc cref="WalkOrder.IsAdded"/>
    public bool IsAdded { get; init; }
}

internal sealed class PickUpOrders() : RuleOrderKind<PickUpOrder>(new("items:pick-up"))
{
    protected override Refusal? TryMake(WorldView world, EntityId who, in PickUpOrder order, out Attach attach)
    {
        attach = default;
        if (!world.Exists(order.Item))
        {
            return Refusal.Gone;
        }
        attach = new Attach(who, new PickUp(order.Item, order.Speed)) { Placing = order.IsAdded ? Placing.AsStep : Placing.Replace };
        return null;
    }

    protected internal override OrderNote Describe(WorldView world, in PickUpOrder order) => new(order.Item);
}

internal sealed class HandOverOrders() : RuleOrderKind<HandOverOrder>(new("items:hand-over"))
{
    protected override Refusal? TryMake(WorldView world, EntityId who, in HandOverOrder order, out Attach attach)
    {
        attach = new Attach(who, new HandOver(order.Item, order.To, order.Speed) { Count = order.Count }) { Placing = order.IsAdded ? Placing.AsStep : Placing.Replace };
        return null;
    }

    protected internal override OrderNote Describe(WorldView world, in HandOverOrder order) => new(order.Item, Number: order.Count, Receiver: order.To);
}

internal sealed class MoveItemsOrders() : OrderKind<MoveItems>(new("items:move"))
{
    protected internal override Refusal? Check(WorldView world, EntityId who, in MoveItems order) =>
        world.Exists(who) ? world.Check(order with { By = who }) : Refusal.Gone;

    protected internal override Refusal? Give(World world, EntityId who, in MoveItems order, out EntityId started)
    {
        started = default;
        return world.Exists(who) ? world.MoveItemsNow(order with { By = who }) : Refusal.Gone;
    }

    protected internal override OrderNote Describe(WorldView world, in MoveItems order)
    {
        ItemMove move = order.Moves is { Count: > 0 } moves ? moves[0] : default;
        return new(move.Item, move.Place?.Position, order.Cause, move.Count, move.To == move.From ? default : move.To);
    }
}
