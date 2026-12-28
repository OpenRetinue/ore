// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>What somebody does by orders of a player or by a key that steers, with what a brain has put between those orders.</summary>
internal static class OrdersOfPlayer
{
    /// <summary>Finds them.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="who">Whose orders.</param>
    /// <param name="line">The line in which orders wait, or null in a game without one.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public static void Find(WorldView world, EntityId who, StackId? line, List<EntityId> found)
    {
        found.Clear();
        using RentedList<EntityId> rules = new();
        if (line is { } orders)
        {
            world.FindStack(who, orders, rules.List);
            foreach (EntityId order in rules.List)
            {
                if (world.GetAttachedBy(order) == default || world.GetParameters(order) is IComesBetween { ComesBetween: true })
                {
                    found.Add(order);
                }
            }
        }
        world.FindRules(who, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetAttachedBy(rule) == default && world.GetParameters(rule) is (Steer or Walk) && !found.Contains(rule))
            {
                found.Add(rule);
            }
        }
    }
}
