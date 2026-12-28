// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Asks for items to move between holders, slots and the ground: to pick up, drop, put on, swap, give and trade. All of it happens
/// or nothing.</summary>
/// <remarks>Whatever has to make way is in the list too. <see cref="WorldView.PlanWear"/> makes it for what somebody puts on. How far away
/// anything is does not matter here.</remarks>
/// <param name="Moves">Each item that moves, once. It can be empty if there are <see cref="Takes"/>.</param>
public readonly record struct MoveItems(IReadOnlyList<ItemMove> Moves)
{
    /// <summary>Who does it, or the default for nobody. They hear of it as <see cref="AsSource"/>.</summary>
    public EntityId By { get; init; }

    /// <summary>What changes hands besides, or null for nothing.</summary>
    public IReadOnlyList<Payment>? Payments { get; init; }

    /// <summary>Whose rule says what is paid besides, such as a store, or the default for nobody. The rule has <see cref="IAskPayment"/>. <see cref="WorldView.AskPayment"/> tells
    /// what it would be.</summary>
    public EntityId PaymentBy { get; init; }

    /// <summary>What somebody has agreed to pay or get by <see cref="PaymentBy"/>, such as the price that a player saw, or null for anything. If one of them would pay more now, or get less, nothing moves,
    /// with <see cref="ItemRefusals.PriceChanged"/>. What finds no room does not count for this.</summary>
    public IReadOnlyList<Payment>? Agreed { get; init; }

    /// <summary>What is used up besides, or null for nothing, such as what a craftsman makes the moved item from.
    /// <see cref="WorldView.PlanTake"/> says which items it would be. What moves in the same request is not among them.</summary>
    public IReadOnlyList<ItemTake>? Takes { get; init; }

    /// <summary>A name of the game for what cannot be told from the moves, such as a trade or a theft, or the default.</summary>
    public DefinitionId Cause { get; init; }
}
