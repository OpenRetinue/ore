// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>Something that a player orders several to do together, so that one answer depends on all of them, such as places for all. It is given through
/// <see cref="PlayerOrders"/>. What each can do alone is an <see cref="OrderKind{TOrder}"/> for each, given with the same
/// <see cref="OrderGiving.With"/>. Only the engine has kinds of this sort, such as <see cref="Formations.FormationOrders.Walk"/>: a game cannot derive its own.</summary>
/// <typeparam name="TOrder">What the order says, without who is told.</typeparam>
public abstract class SharedOrderKind<TOrder>
    where TOrder : struct
{
    internal SharedOrderKind(DefinitionId name) => Name = name;

    /// <summary>Its name in the list.</summary>
    public DefinitionId Name { get; }

    /// <summary>Gives it to all who are not refused yet, and lands it.</summary>
    /// <param name="world">The world, between two steps.</param>
    /// <param name="who">Who is told.</param>
    /// <param name="order">What the order says.</param>
    /// <param name="answers">One for each of them, with why some are refused already. Gets the others.</param>
    /// <returns>Why nobody does it, or null.</returns>
    internal abstract Refusal? Give(World world, IReadOnlyList<EntityId> who, in TOrder order, Span<SharedOrderAnswer> answers);

    internal abstract OrderNote Describe(in TOrder order);
}

/// <param name="Started">The rule that the order has started for this one, or the default.</param>
/// <param name="Refusal">Why this one was refused, or null.</param>
internal readonly record struct SharedOrderAnswer(EntityId Started, Refusal? Refusal);
