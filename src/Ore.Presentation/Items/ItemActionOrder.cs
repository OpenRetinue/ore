// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Items;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Presentation.Items;

internal readonly record struct ItemActionOrder(ItemAction Action, AbilityTarget? Target);

internal sealed class ItemActionOrders() : OrderKind<ItemActionOrder>(new("items:act"))
{
    public static readonly ItemActionOrders Instance = new();

    protected override Refusal? Check(WorldView world, EntityId who, in ItemActionOrder order) => world.Exists(who) ? order.Action.Check(world, order.Target) : Refusal.Gone;

    protected override Refusal? Give(World world, EntityId who, in ItemActionOrder order, out EntityId started)
    {
        started = default;
        // What was asked for just before may have moved the item.
        world.Land();
        Refusal? refusal = world.Exists(who) ? order.Action.Do(world, order.Target) : Refusal.Gone;
        world.Land();
        return refusal;
    }

    protected override OrderNote Describe(WorldView world, in ItemActionOrder order)
    {
        EntityId item = order.Action.Item;
        ItemMove move = order.Action.Request.Moves?.FirstOrDefault(move => move.Item == item) ?? default;
        return new(item, move.Place?.Position, DefinitionId.TryCreate(order.Action.Name, out DefinitionId name) ? name : default, move.Count, move.To == move.From ? default : move.To);
    }
}
