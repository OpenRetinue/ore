// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>An order that attaches a rule to whoever is told, such as to go to a thing and use it. The world checks it as it checks the rule. A game derives its own, such as to
/// talk to somebody.</summary>
/// <typeparam name="TOrder">What the order says, without who is told.</typeparam>
/// <param name="name">Its name in the list, such as <c>game:talk</c>.</param>
public abstract class RuleOrderKind<TOrder>(DefinitionId name) : OrderKind<TOrder>(name)
    where TOrder : struct
{
    /// <summary>Makes what the world is asked for.</summary>
    /// <param name="world">The world, in which whoever is told exists.</param>
    /// <param name="who">Who is told.</param>
    /// <param name="order">What the order says.</param>
    /// <param name="attach">The rule for them.</param>
    /// <returns>Why there is none to ask for, or null.</returns>
    protected abstract Refusal? TryMake(WorldView world, EntityId who, in TOrder order, out Attach attach);

    /// <inheritdoc/>
    protected internal sealed override Refusal? Check(WorldView world, EntityId who, in TOrder order) =>
        TryMakeFor(world, who, order, out Attach attach) is { } refusal ? refusal
        : RuleOrder.Check(world, attach);

    /// <inheritdoc/>
    protected internal sealed override Refusal? Give(World world, EntityId who, in TOrder order, out EntityId started)
    {
        started = default;
        return TryMakeFor(world.View, who, order, out Attach attach) is { } refusal ? refusal : RuleOrder.Give(world, attach, out started);
    }

    private Refusal? TryMakeFor(WorldView world, EntityId who, in TOrder order, out Attach attach)
    {
        attach = default;
        return world.Exists(who) ? TryMake(world, who, order, out attach) : Refusal.Gone;
    }
}

// A rule that is attached for an order. Whoever has the same one already is not refused.
internal static class RuleOrder
{
    private static readonly DefinitionId Same = new("ore:same-as-present");

    public static Refusal? Check(WorldView world, in Attach attach) => world.Check(attach) is { } why && why.Kind != Same ? why : null;

    public static Refusal? Give(World world, in Attach attach, out EntityId started)
    {
        if (world.TryAttach(attach, out started, out Refusal? why))
        {
            return null;
        }
        if (why.Kind != Same)
        {
            return why;
        }
        started = FindPresent(world.View, attach.Owner, attach.Parameters);
        return null;
    }

    private static EntityId FindPresent(WorldView world, EntityId who, RuleParameters wanted)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(who, rules.List);
        return rules.List.Find(rule => world.GetAttachedBy(rule) == default && world.GetParameters(rule).Equals(wanted));
    }
}
