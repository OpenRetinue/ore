// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>Something that a player can order, given through <see cref="PlayerOrders"/>. A game derives its own.</summary>
/// <typeparam name="TOrder">What the order says, without who is told.</typeparam>
/// <param name="name">Its name in the list, such as <c>game:talk</c>.</param>
public abstract class OrderKind<TOrder>(DefinitionId name)
    where TOrder : struct
{
    /// <summary>Its name in the list, such as <c>game:talk</c>.</summary>
    public DefinitionId Name { get; } = name;

    /// <summary>Whether it is taken although <see cref="PlayerOrdersOptions.CheckAny"/> refuses all others: one that only ends what an earlier order has begun, such as when a button is
    /// let go, and one that belongs to what refuses the others, such as an answer in a talk.</summary>
    protected internal virtual bool IgnoresCheckAny => false;

    /// <summary>Whether a button that stays pressed gives it again once what it has started is over, such as an attack.</summary>
    protected internal virtual bool RepeatsWhileHeld => false;

    /// <summary>Whether it is under way only as long as the button stays pressed, such as a stick that steers. The world is then asked in each call, and what the order has started is
    /// ended when the button is let go, or when the order is refused.</summary>
    protected internal virtual bool LastsWhileHeld => false;

    /// <summary>For how many seconds a button that stays pressed waits after such a refusal, or null for one that is an answer of its own. What passes by itself, such as a cool-down, is no
    /// new line of the list.</summary>
    protected internal virtual double? GetSecondsToWait(Refusal refusal) => null;

    /// <summary>Why it would be refused now, or null, such as to find what a click means.</summary>
    protected internal abstract Refusal? Check(WorldView world, EntityId who, in TOrder order);

    /// <summary>Gives it, unless <see cref="Check"/> refuses it, and lands it.</summary>
    /// <param name="world">The world, between two steps.</param>
    /// <param name="who">Who is told.</param>
    /// <param name="order">What the order says.</param>
    /// <param name="started">The rule that it has started, by which its end is found, or the default for none.</param>
    /// <returns>Why it was refused, or null. Whoever does it already is not refused.</returns>
    protected internal abstract Refusal? Give(World world, EntityId who, in TOrder order, out EntityId started);

    /// <summary>What the list says of it.</summary>
    protected internal abstract OrderNote Describe(WorldView world, in TOrder order);
}

/// <summary>What the list says of an order.</summary>
/// <param name="Target">Whom or what it is aimed at, or the default.</param>
/// <param name="Place">Where, or null.</param>
/// <param name="What">What is used or chosen, such as an ability, or the default.</param>
/// <param name="Number">How many or which, or null.</param>
/// <param name="Receiver">Who gets the target, such as whoever holds an item afterwards, or the default.</param>
public readonly record struct OrderNote(EntityId Target = default, Vector3? Place = null, DefinitionId What = default, double? Number = null, EntityId Receiver = default);
