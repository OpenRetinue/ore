// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>An item that somebody is to wear, for <see cref="WorldView.PlanWear"/>.</summary>
/// <param name="Item">The item, wherever it is.</param>
/// <param name="Slots">The slots that it takes, or none to take it off.</param>
public readonly record struct ItemInSlots(EntityId Item, SlotSet Slots);
