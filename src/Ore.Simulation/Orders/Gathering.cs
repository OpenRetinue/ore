// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Orders;

/// <summary>For a rule that waits for others before it goes on, such as the use of a lever that moves the platform on which they stand. It sends each to a place with
/// <see cref="Send"/>, such as those of <see cref="FindParty"/>, and asks from time to time whether <see cref="IsAnybodyOnTheWay"/>. Whoever finds no way, comes no further, goes down or
/// gets another order is not waited for. When the rule ends, all are free.</summary>
public static class Gathering
{
    // In metres.
    private const float SpareRoom = 0.5f;

    /// <summary>Finds the party of somebody: they themselves, their group in the order in which it was joined, and whom these have summoned. Whoever is down, dead or away is not in
    /// it.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Whose party it is.</param>
    // Once for each gathering.
    [IgnoreAllocation]
    public static IReadOnlyList<EntityId> FindParty(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        List<EntityId> party = [who];
        if (world.TryGetGroup(who, out EntityId group))
        {
            List<EntityId> members = [];
            world.FindMembers(group, members);
            party.AddRange(members.Where(member => member != who));
        }
        List<EntityId> made = [];
        Abilities.AbilityOrigins.FindMade(world, made);
        // Those that somebody summoned who was summoned come after them.
        party.AddRange(made.Where(one => !party.Contains(one) && party.Contains(Abilities.AbilityOrigins.FindMaker(world, one))));
        party.RemoveAll(one => !world.IsUp(one) || !world.TryGetBody(one, out _) || !world.TryGetPlace(one, out _));
        return party;
    }

    /// <summary>Gives somebody the order <see cref="Gather"/> in place of what they do. It ends with the rule that gives it, also when that rule falls asleep.</summary>
    /// <param name="rule">The rule that waits for them.</param>
    /// <param name="who">Who is sent.</param>
    /// <param name="order">Where to.</param>
    public static void Send(RuleContext rule, EntityId who, Gather order)
    {
        ArgumentNullException.ThrowIfNull(order);
        rule.Attach(new Attach(who, order) { Lasts = Lasts.WhileAwake }, out _).MayBeRefused();
    }

    /// <summary>Whether somebody whom a rule has sent has to be waited for. Whoever is held, such as by a throw, has to be.</summary>
    /// <param name="rule">The rule that has sent them.</param>
    /// <param name="orders">The orders of the game.</param>
    public static bool IsAnybodyOnTheWay(RuleContext rule, ActorOrders orders)
    {
        ArgumentNullException.ThrowIfNull(orders);
        using RentedList<EntityId> present = new();
        FindOrders(rule, orders, present.List);
        foreach (EntityId order in present.List)
        {
            if (!rule.World.TryGetState(order, out GatherState state) || !state.IsThere)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Finds those whom a rule has sent and who still come or are there, such as to send them elsewhere. Whoever got another order is not among them.</summary>
    /// <param name="rule">The rule that has sent them.</param>
    /// <param name="orders">The orders of the game.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public static void FindSent(RuleContext rule, ActorOrders orders, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(found);
        FindOrders(rule, orders, found);
        for (int index = 0; index < found.Count; index++)
        {
            found[index] = rule.World.GetOwner(found[index]);
        }
    }

    // Without those of whoever was told to do something else first.
    private static void FindOrders(RuleContext rule, ActorOrders orders, List<EntityId> found)
    {
        WorldView world = rule.World;
        using RentedList<EntityId> sent = new();
        using RentedList<EntityId> line = new();
        world.FindRulesAttachedBy(rule.Id, sent.List);
        found.Clear();
        foreach (EntityId order in sent.List)
        {
            if (world.GetParameters(order) is Gather)
            {
                world.FindStack(world.GetOwner(order), orders.Line, line.List);
                if (line.List[0] == order)
                {
                    found.Add(order);
                }
            }
        }
    }

    /// <summary>Frees all whom a rule has sent, such as when it goes on after what they came for. They are free without it when the rule ends.</summary>
    /// <param name="rule">The rule that has sent them.</param>
    public static void Release(RuleContext rule)
    {
        using RentedList<EntityId> sent = new();
        rule.World.FindRulesAttachedBy(rule.Id, sent.List);
        foreach (EntityId order in sent.List)
        {
            if (rule.World.GetParameters(order) is Gather)
            {
                rule.End(order);
            }
        }
    }

    // Somebody else can stand on the very place, and then they stand beside that one.
    internal static bool IsThere(WorldView world, EntityId who, Gather order)
    {
        if (order.Deck != default)
        {
            return IsOnDeck(world, who, order.Deck);
        }
        world.TryGetBody(who, out CylinderShape body);
        Vector3 way = order.Place.Position - world.GetPlace(who).Position;
        return GroundRunner.LengthAlongGround(way) <= (2 * body.Radius) + SpareRoom && Math.Abs(way.Y) <= body.Height;
    }

    /// <summary>Whether somebody stands on the deck of a platform.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Who stands there.</param>
    /// <param name="deck">The volume of the platform. Its underside is a little below the ground in it.</param>
    public static bool IsOnDeck(WorldView world, EntityId who, EntityId deck)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Exists(deck) || !world.IsVolume(deck) || !world.TryGetPlace(who, out NavigationPlace place))
        {
            return false;
        }
        Volume volume = world.GetVolume(deck);
        return volume.Shape.Contains(volume.Position, place.Position);
    }
}
