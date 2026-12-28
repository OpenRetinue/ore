// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Characters.Equipment;

/// <summary>An item and the slots it takes.</summary>
/// <param name="Item">The number that the caller gives the item, such as its index in a list.</param>
/// <param name="Slots">All the slots that it takes at once.</param>
public readonly record struct WornItem(int Item, SlotSet Slots);
