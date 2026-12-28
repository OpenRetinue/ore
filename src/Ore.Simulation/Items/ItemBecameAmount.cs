// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Items that somebody got have become an amount, such as coins the money of a party, by <see cref="Definitions.EntityDefinition.Becomes"/>. It is told to
/// whoever has the amount, and to whoever did it as <see cref="AsSource"/>.</summary>
/// <param name="Of">Who has the amount: the receiver, or their group.</param>
/// <param name="Amount">The amount.</param>
/// <param name="Count">How many items became it.</param>
/// <param name="Left">How many had no room below the maximum. Those of a move stay where they were, and those of something new are not made.</param>
/// <param name="Item">The item. It can be gone.</param>
/// <param name="To">Who was to get it: somebody, or a bag that they carry.</param>
/// <param name="By">Who did it, or the default for nobody.</param>
/// <param name="Cause">As in <see cref="MoveItems.Cause"/>.</param>
public readonly record struct ItemBecameAmount(EntityId Of, Amount Amount, int Count, int Left, EntityId Item, EntityId To, EntityId By, DefinitionId Cause);
