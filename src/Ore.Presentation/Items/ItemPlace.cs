// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Items;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Presentation.Items;

/// <summary>What the button does when a place takes the item on the pointer.</summary>
[Flags]
public enum ItemPlaceTakes
{
    /// <summary>It goes down.</summary>
    OnPress = 1,

    /// <summary>It goes up.</summary>
    OnRelease = 2,

    /// <summary>Either, so that an item can be dragged there, or taken by a click and laid down by another.</summary>
    OnBoth = OnPress | OnRelease,
}

/// <summary>Something under the pointer that can take the item of a <see cref="CursorItem"/>.</summary>
public abstract record ItemPlace
{
    private ItemPlace()
    {
    }

    /// <summary>When it takes the item.</summary>
    public ItemPlaceTakes Takes { get; init; } = ItemPlaceTakes.OnBoth;

    /// <summary>A cell in the grid of a holder, as for <see cref="ItemActions.SendTo"/>.</summary>
    /// <param name="holder">Whose grid it is.</param>
    /// <param name="cell">The first column and row that the item is to take, such as by <see cref="GridLanding.Nearest"/>.</param>
    public static ItemPlace InGrid(EntityId holder, GridCell cell) => new Cell(holder, cell);

    /// <summary>A holder who gets it at once, such as by a portrait or a closed bag. It goes into piles of the same and then the first free place.</summary>
    public static ItemPlace With(EntityId holder) => new Holder(holder);

    /// <summary>Somebody to whom it is brought by <see cref="ItemOrders.HandOver"/>, such as a person in the world. The game has to have
    /// <see cref="HandOverRules.AddHandingOver"/>.</summary>
    /// <param name="who">Who gets it.</param>
    /// <param name="speed">How fast to walk there, in metres per second.</param>
    public static ItemPlace WalkTo(EntityId who, float speed) => new Person(who, speed);

    /// <summary>Slots in which it is worn, as for <see cref="ItemActions.Equip"/>.</summary>
    /// <param name="wearer">Who is to wear it.</param>
    /// <param name="slots">The slots, or null for those that fit best.</param>
    public static ItemPlace On(EntityId wearer, SlotSet? slots = null) => new Worn(wearer, slots);

    /// <summary>The ground.</summary>
    public static ItemPlace OnGround(NavigationPlace place) => new Ground(place);

    /// <summary>A place of the game's own, such as a fire that burns what is thrown into it.</summary>
    /// <param name="find">What laying the item down there does.</param>
    public static ItemPlace Of(Func<WorldView, CursorItem, ItemAction> find)
    {
        ArgumentNullException.ThrowIfNull(find);
        return new Own(find);
    }

    internal abstract ItemAction Find(WorldView world, ItemActions actions, CursorItem cursor);

    internal sealed record Person(EntityId Who, float Speed) : ItemPlace
    {
        public HandOverOrder OrderFor(CursorItem cursor) => new(cursor.Item, Who, Speed, cursor.Count);

        internal override ItemAction Find(WorldView world, ItemActions actions, CursorItem cursor) =>
            new(ItemActionNames.HandOver, cursor.Item, default, cursor.CheckOrder(OrderFor(cursor)));
    }

    private sealed record Cell(EntityId Who, GridCell At) : ItemPlace
    {
        internal override ItemAction Find(WorldView world, ItemActions actions, CursorItem cursor) =>
            ItemActions.SendTo(world, cursor.By, cursor.Item, Who, At, count: cursor.Count, mayWait: true);
    }

    private sealed record Holder(EntityId Who) : ItemPlace
    {
        internal override ItemAction Find(WorldView world, ItemActions actions, CursorItem cursor) =>
            ItemActions.SendTo(world, cursor.By, cursor.Item, Who, count: cursor.Count);
    }

    private sealed record Worn(EntityId Wearer, SlotSet? Slots) : ItemPlace
    {
        internal override ItemAction Find(WorldView world, ItemActions actions, CursorItem cursor) =>
            actions.Equip(world, cursor.By, Wearer, cursor.Item, Slots, mayWait: true, cursor.Count);
    }

    private sealed record Ground(NavigationPlace At) : ItemPlace
    {
        internal override ItemAction Find(WorldView world, ItemActions actions, CursorItem cursor) =>
            ItemActions.Drop(world, cursor.By, cursor.Item, At, cursor.Count);
    }

    private sealed record Own(Func<WorldView, CursorItem, ItemAction> Action) : ItemPlace
    {
        internal override ItemAction Find(WorldView world, ItemActions actions, CursorItem cursor) => Action(world, cursor);
    }
}
