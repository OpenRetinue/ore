// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>What one item does in <see cref="MoveItems"/>.</summary>
/// <param name="Item">The item.</param>
/// <param name="From">Who holds it now, or the default if it lies on the ground. If it is elsewhere by then, nothing moves.</param>
/// <param name="To">Who holds it afterwards, which can be the same one, or the default for the ground.</param>
public readonly record struct ItemMove(EntityId Item, EntityId From, EntityId To)
{
    /// <summary>The slots in which it is worn afterwards, or none if it is only carried.</summary>
    public SlotSet Slots { get; init; }

    /// <summary>Whether it is put on where it fits, with what has to come off for it, as <see cref="Equipment.Plan"/> says at the moment of the request. The slots
    /// are left out then.</summary>
    public bool Wear { get; init; }

    /// <summary>The cell that it takes in a <see cref="GridRoom"/>, or null for the first free one. It is refused if something that does
    /// not move lies there.</summary>
    public GridCell? Cell { get; init; }

    /// <summary>Whether it may be without a cell if a <see cref="GridRoom"/> has no room for it, such as what makes room for another item, or what is bought onto the pointer. It is held as any
    /// other, and gets a cell with the next change that leaves room. Only one item of a grid can wait so, and nothing that takes cells comes in from elsewhere meanwhile. Only for what is
    /// carried afterwards, without a <see cref="Cell"/> or <see cref="Into"/>. What its holder had before waits as a whole, without <see cref="Count"/> and <see cref="Joins"/>.</summary>
    public bool MayWait { get; init; }

    /// <summary>Where it lies afterwards, for the ground only. ORE does not look for a free place.</summary>
    public NavigationPlace? Place { get; init; }

    /// <summary>How it is turned there, in radians as for a body, for the ground only.</summary>
    public float Facing { get; init; }

    /// <summary>How many of a pile move, or null for all of it. The others stay, and those that move are an item of their own.</summary>
    public int? Count { get; init; }

    /// <summary>Whether it fills the piles of its kind that the new holder carries, the fullest first. Only what is left takes a place. Items join that are alike in
    /// all that is saved of them.</summary>
    public bool Joins { get; init; }

    /// <summary>The pile that it goes into, as when a player puts one on another, or the default. The new holder has it, worn or not. What it has no room for stays.</summary>
    public EntityId Into { get; init; }

    /// <summary>The identifier for the part that moves, if it is only a part.</summary>
    internal EntityId Part { get; init; }
}
