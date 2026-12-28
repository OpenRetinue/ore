// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>Ends what somebody does by orders of a player or by a key that steers, see <see cref="ActorOrders.Stop"/>. What a rule has ordered, such as to keep a place in a
/// formation, goes on, but for a use between the orders of a player.</summary>
public readonly record struct StopOrder;

internal sealed class StopOrders(StackId line) : OrderKind<StopOrder>(new("ore:stop"))
{
    protected internal override Refusal? Check(WorldView world, EntityId who, in StopOrder order) => world.Exists(who) ? null : Refusal.Gone;

    protected internal override Refusal? Give(World world, EntityId who, in StopOrder order, out EntityId started)
    {
        started = default;
        // What was asked for just before is among them.
        world.Land();
        if (Check(world.View, who, order) is { } refusal)
        {
            return refusal;
        }
        using RentedList<EntityId> orders = new();
        OrdersOfPlayer.Find(world.View, who, line, orders.List);
        foreach (EntityId one in orders.List)
        {
            world.End(one);
        }
        world.Land();
        return null;
    }

    protected internal override OrderNote Describe(WorldView world, in StopOrder order) => default;
}
