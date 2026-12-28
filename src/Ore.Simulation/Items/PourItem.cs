// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Asks for what is in one item to be poured into another that holds the same, by <see cref="ItemUse.Pours"/>, as far as there is room. One and the same has to carry
/// both. An item that is empty then is used up, unless it <see cref="ItemUse.Stays"/>. A rule of either, of whoever holds them or of the world can refuse it.</summary>
/// <param name="From">The item that is poured out. Of a pile the opened one goes first.</param>
/// <param name="Into">The item that is filled. A pile is filled up to what all of it holds.</param>
public readonly record struct PourItem(EntityId From, EntityId Into)
{
    /// <summary>Who does it, or the default for nobody.</summary>
    public EntityId By { get; init; }

    /// <summary>A name of the game for why, or the default.</summary>
    public DefinitionId Cause { get; init; }
}

/// <summary>Told to the item that was filled, when something was poured from another into it.</summary>
/// <param name="From">The item that was poured out, which is gone if nothing is left in it and it does not stay.</param>
/// <param name="FromHolder">Who holds it.</param>
/// <param name="Into">The item that was filled.</param>
/// <param name="IntoHolder">Who holds that one.</param>
/// <param name="Amount">How much was poured, in what <see cref="WorldView.GetLeft"/> counts.</param>
/// <param name="Left">What is left in the first.</param>
/// <param name="By">Who did it, or the default for nobody.</param>
/// <param name="Cause">As <see cref="PourItem.Cause"/>.</param>
public readonly record struct ItemPoured(EntityId From, EntityId FromHolder, EntityId Into, EntityId IntoHolder, double Amount, double Left, EntityId By, DefinitionId Cause);
