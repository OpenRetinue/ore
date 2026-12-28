// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>What becomes of a list that an item remembers, such as what was paid for it, when the item moves and when piles join. Two piles that differ only in it do join.</summary>
/// <typeparam name="T">An entry of the list.</typeparam>
public abstract class ItemMemory<T>
    where T : struct
{
    /// <summary>Whether it is a matter of this holder, such as of a store. Then it counts and ends there as with <see cref="StateKind.EndsWithHolder"/>: what comes does not join a pile that has it, and what leaves loses it,
    /// with all that is in it.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="holder">Who has the item, or the default for the ground.</param>
    protected internal abstract bool EndsWith(WorldView world, EntityId holder);

    /// <summary>Whether whoever asks for a payment writes it anew for all that they get or give in a trade. Until then the item keeps what it has, and a pile what it had.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="asker">Whom <see cref="Items.MoveItems.PaymentBy"/> names.</param>
    protected internal abstract bool IsWrittenBy(WorldView world, EntityId asker);

    /// <summary>Says what a pile remembers once another has joined it.</summary>
    /// <param name="pile">What it remembered before.</param>
    /// <param name="other">What the other one did.</param>
    /// <param name="joined">Gets the entries, and is empty before.</param>
    protected internal abstract void Join(IReadOnlyList<T> pile, IReadOnlyList<T> other, List<T> joined);
}
