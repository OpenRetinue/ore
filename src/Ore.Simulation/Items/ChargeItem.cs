// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Asks for an item with <see cref="ItemUse"/> to be filled again, such as a wand that stays when it is empty. It may be held or lie on the ground. A rule of
/// the item or of the world can refuse it.</summary>
/// <param name="Item">The item. A pile is filled up to what all of it holds.</param>
/// <param name="Amount">How much is added, in what <see cref="WorldView.GetLeft"/> counts, or null for all that is missing. What it has no room for is lost.</param>
public readonly record struct ChargeItem(EntityId Item, double? Amount = null)
{
    /// <summary>A name of the game for why, such as a shrine, or the default.</summary>
    public DefinitionId Cause { get; init; }
}

/// <summary>Told when an item has been charged.</summary>
/// <param name="Item">The item.</param>
/// <param name="Holder">Who holds it, or the default for one on the ground.</param>
/// <param name="Added">How much was added.</param>
/// <param name="Left">What is in it now.</param>
/// <param name="Cause">As <see cref="ChargeItem.Cause"/>.</param>
public readonly record struct ItemCharged(EntityId Item, EntityId Holder, double Added, double Left, DefinitionId Cause);
