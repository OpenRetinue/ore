// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Items;

/// <summary>The kinds of <see cref="Refusal"/> of <see cref="MoveItems"/>, for an interface that says why.</summary>
public static class ItemRefusals
{
    /// <summary>The item is not where the request says. Somebody else may have been faster.</summary>
    public static DefinitionId Elsewhere { get; } = new("ore:elsewhere");

    /// <summary>The item is worn in a slot that another one is to take.</summary>
    public static DefinitionId SlotTaken { get; } = new("ore:slot-taken");

    /// <summary><see cref="ItemOptions.CanWear"/> has refused the item, and has not named a kind of its own.</summary>
    public static DefinitionId Requirement { get; } = new("ore:requirement");

    /// <summary>The item cannot be worn in these slots, or in none of this wearer.</summary>
    public static DefinitionId DoesNotFit { get; } = new("ore:does-not-fit");

    /// <summary>A pile cannot be divided, or two items cannot be one pile, since they are not alike.</summary>
    public static DefinitionId DoesNotJoin { get; } = new("ore:does-not-join");

    /// <summary>The wearer is changing their set of weapons.</summary>
    public static DefinitionId SwitchingSet { get; } = new(SwitchingSetRule.Name);

    /// <summary>The holder or the pile has no room.</summary>
    public static DefinitionId NoRoom { get; } = new("ore:no-room");

    /// <summary>The item would become an amount, by <see cref="Definitions.EntityDefinition.Becomes"/>, and whoever has it has the most already.</summary>
    public static DefinitionId AmountFull { get; } = new("ore:amount-full");

    /// <summary>Nobody says what is to be paid, since <see cref="MoveItems.PaymentBy"/> has no rule for it or that rule does nothing now, such as a store that is closed.</summary>
    public static DefinitionId DoesNotTrade { get; } = new("ore:does-not-trade");

    /// <summary>Somebody would pay more than <see cref="MoveItems.Agreed"/> says, or get less.</summary>
    public static DefinitionId PriceChanged { get; } = new("ore:price-changed");

    /// <summary>The store does not sell the item: it is its own, or has no price.</summary>
    public static DefinitionId NotForSale { get; } = new("ore:not-for-sale");

    /// <summary>The store does not buy such an item.</summary>
    public static DefinitionId NotWanted { get; } = new("ore:not-wanted");

    /// <summary>The item is traded and holds others, which nobody would pay for.</summary>
    public static DefinitionId HoldsOthers { get; } = new("ore:holds-others");

    /// <summary>The weapon of a blow is not in the hand of whoever strikes.</summary>
    public static DefinitionId NotInUse { get; } = new("ore:not-in-use");

    /// <summary>Whoever is to pay has not enough, or a pile has fewer than are to move.</summary>
    public static DefinitionId NotEnough { get; } = new("ore:not-enough");

    /// <summary>The item is not there any more, or nobody has it from whom the user may take it, such as after somebody has sold it or used it up.</summary>
    public static DefinitionId Gone { get; } = new("ore:item-gone");

    /// <summary>Nothing is left in the item, which stays all the same.</summary>
    public static DefinitionId Empty { get; } = new("ore:item-empty");

    /// <summary>All that the item gives is full already.</summary>
    public static DefinitionId NothingMissing { get; } = new("ore:nothing-missing");

    /// <summary>Somebody is about to use the item that is to be poured out.</summary>
    public static DefinitionId InUse { get; } = new("ore:item-in-use");

    /// <summary>The item is to be charged or poured into, and is full already.</summary>
    public static DefinitionId Full { get; } = new("ore:item-full");

    /// <summary>The item is to be charged, and has no <see cref="ItemUse"/>.</summary>
    public static DefinitionId NoUse { get; } = new("ore:item-no-use");

    /// <summary>The item is to get the next rarity, and there is none for it, such as for a unique one or one that stacks.</summary>
    public static DefinitionId NoHigherRarity { get; } = new("ore:no-higher-rarity");

    /// <summary>The item is to get the next rarity, and its item level is lower than <see cref="Modifiers.ItemRarity.LeastItemLevel"/>, which <see cref="Refusal.Number"/> says.</summary>
    public static DefinitionId LevelTooLow { get; } = new("ore:item-level-too-low");

    /// <summary>What the item is made with has changed since the request was worked out.</summary>
    public static DefinitionId Changed { get; } = new("ore:item-changed");

    /// <summary>There are not enough items to use up. <see cref="Refusal.Subject"/> has all that are missing as <see cref="MissingItems"/>,
    /// and <see cref="Refusal.Number"/> and <see cref="Refusal.Of"/> the first of them.</summary>
    public static DefinitionId NotEnoughItems { get; } = new("ore:not-enough-items");
}
