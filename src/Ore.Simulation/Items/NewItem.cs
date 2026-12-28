// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Makes a new entity an item. It has no body, so nobody walks around it.</summary>
public readonly record struct NewItem
{
    /// <summary>An item that somebody or something holds. It is refused if its slot is taken or there is no room, and
    /// nobody asks whether they may wear it.</summary>
    /// <param name="holder">Who holds it, such as an actor, a chest or another item.</param>
    /// <param name="slots">The slots in which it is worn, or none if it is only carried.</param>
    public NewItem(EntityId holder, SlotSet slots = default)
    {
        Holder = holder != default ? holder : throw new ArgumentException("The default identifier is no entity.", nameof(holder));
        Slots = slots;
    }

    /// <summary>An item that lies on the ground.</summary>
    public NewItem(NavigationPlace place) =>
        Place = BodyBounds.IsFinite(place.Position) ? place
            : throw new ArgumentException($"Nothing can lie at {place}.", nameof(place));

    /// <summary>Who holds it, or the default if it lies on the ground.</summary>
    public EntityId Holder { get; }

    /// <summary>The slots in which it is worn, or none if it is carried or lies on the ground.</summary>
    public SlotSet Slots { get; }

    /// <summary>Where it lies, or the default if somebody holds it.</summary>
    public NavigationPlace Place { get; }

    /// <summary>The cell that it takes if it is carried, as in <see cref="ItemMove.Cell"/>.</summary>
    public GridCell? Cell { get; init; }

    /// <summary>How it is turned on the ground, in radians as for a body.</summary>
    /// <exception cref="ArgumentException">It is not finite.</exception>
    public float Facing
    {
        get;
        init => field = float.IsFinite(value) ? value : throw new ArgumentException($"Nothing can face {value}.", nameof(value));
    }

    /// <summary>How many it stands for, up to the <see cref="Definitions.EntityDefinition.Stack"/> of its definition.</summary>
    public int Count { get; init; } = 1;

    /// <summary>Whether it fills the piles of its kind that the holder carries first, as with <see cref="ItemMove.Joins"/>. Only what is left becomes an item and needs room, and
    /// if there is none for it, nothing is made. If nothing is left, the new entity is gone at once. One with rules of its own joins nothing.</summary>
    public bool Joins { get; init; }

    /// <summary>Whether what finds no room in the amount that it becomes stays with the holder as an item. Otherwise it is not made.</summary>
    public bool KeepsRest { get; init; }

    /// <summary>Whether it stays with the holder without a cell if there is no room for it, as with <see cref="ItemMove.MayWait"/>.</summary>
    public bool MayWait { get; init; }
}
