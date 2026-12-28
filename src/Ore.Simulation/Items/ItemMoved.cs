// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>An item has another holder or other slots, or lies somewhere else. It is told to the item, and to whoever did it as
/// <see cref="AsSource"/>.</summary>
/// <param name="Item">The item.</param>
/// <param name="From">Who held it, or the default for the ground.</param>
/// <param name="SlotsBefore">The slots in which it was worn.</param>
/// <param name="To">Who holds it, or the default for the ground.</param>
/// <param name="Slots">The slots in which it is worn.</param>
/// <param name="By">Who did it, or the default for nobody.</param>
/// <param name="Cause">As in <see cref="MoveItems.Cause"/>.</param>
public readonly record struct ItemMoved(
    EntityId Item, EntityId From, SlotSet SlotsBefore, EntityId To, SlotSet Slots, EntityId By, DefinitionId Cause)
{
    /// <summary>How many of a pile did.</summary>
    public int Count { get; init; } = 1;

    /// <summary>The item that they are now: the same one, a new one for a part of a pile, the pile that they went into, or whoever has the amount that they became. A pile that goes into several is told once for
    /// each.</summary>
    public EntityId Became { get; init; } = Item;

    /// <summary>The name that the item had before, or the default for none. It has none any more once another pile has joined it.</summary>
    public DefinitionId Name { get; init; }
}
