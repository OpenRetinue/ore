// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities.Bars;

/// <summary>What a <see cref="BarAction"/> stands for.</summary>
public enum BarActionKind
{
    /// <summary>An ability, by its id.</summary>
    Ability,

    /// <summary>The attack of a set of weapons, see <see cref="ActionBars.Attack"/>.</summary>
    Attack,

    /// <summary>What lies in a slot. It is read when asked and never copied.</summary>
    Slot,

    /// <summary>One of a kind of item, by its id, that of one that others inherit from, or a mark.</summary>
    Item,
}

/// <summary>What is on a place of an action bar. It holds only names and numbers, so nothing in it is gone when an item is.</summary>
/// <param name="Kind">What it stands for.</param>
/// <param name="Id">The id of the ability or of the kind of item, or the name of the slot. Null for an attack.</param>
/// <param name="Set">The set of weapons that is taken in hand first, or null for the one in hand.</param>
public readonly record struct BarAction(BarActionKind Kind, DefinitionId? Id, int? Set)
{
    /// <summary>An ability, with the set of weapons that it needs, if it needs one.</summary>
    public static BarAction OfAbility(DefinitionId ability, int? set = null) => new(BarActionKind.Ability, ability, set);

    /// <summary>The attack of a set of weapons, or of the one in hand.</summary>
    public static BarAction OfAttack(int? set = null) => new(BarActionKind.Attack, null, set);

    /// <summary>What lies in a slot of the user, or of something that they wear, such as the first page of a book.</summary>
    /// <param name="slot">The name of the slot in its layout.</param>
    public static BarAction OfSlot(string slot) => new(BarActionKind.Slot, new DefinitionId(slot), null);

    /// <summary>One of a kind of item, as <see cref="Abilities.FindSupply"/> chooses it.</summary>
    public static BarAction OfItem(DefinitionId kind) => new(BarActionKind.Item, kind, null);

    // An ability is on one place of a row, whatever set it comes with.
    internal bool IsSame(BarAction other) => Kind == other.Kind && Id == other.Id && (Kind != BarActionKind.Attack || Set == other.Set);
}

/// <summary>What the use of a place would do now.</summary>
/// <param name="Ability">The ability, or null if there is nothing to use.</param>
/// <param name="Item">The item that is used up for it, or the default.</param>
/// <param name="Set">The set of weapons that is taken in hand first, or null.</param>
/// <param name="Supply">For a kind of item, what the user has of it.</param>
public readonly record struct BarUse(AbilityDefinition? Ability, EntityId Item, int? Set, ItemSupply Supply);
