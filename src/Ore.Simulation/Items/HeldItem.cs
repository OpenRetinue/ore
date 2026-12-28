// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>An item that somebody has before or after a change.</summary>
/// <param name="Item">The item.</param>
/// <param name="Holder">Who holds it, which is a bag if it is inside one.</param>
/// <param name="Slots">The slots in which its holder wears it, or none.</param>
public readonly record struct HeldItem(EntityId Item, EntityId Holder, SlotSet Slots)
{
    /// <summary>How many the item stands for then, which counts for a limit by weight.</summary>
    public int Count { get; init; } = 1;

    /// <summary>Whether it is a part that a change takes from the pile <see cref="Item"/>. The rest of the pile may be in the same list.</summary>
    public bool IsPart { get; init; }
}
