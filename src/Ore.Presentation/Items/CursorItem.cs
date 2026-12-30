// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Items;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Presentation.Items;

/// <summary>The item on the pointer of a player, for all windows and the world together. It is only a mark: the item stays where it lies, with whoever has it, until it is laid
/// down, so that nothing is lost when a window closes or the game is saved. What makes room for another item and finds none itself waits with whoever has it, by <see cref="ItemMove.MayWait"/>,
/// and gets a place when it is let go.</summary>
/// <param name="actions">Works out what laying it down does.</param>
/// <param name="orders">The orders of the player, among which it is laid down.</param>
public sealed class CursorItem(ItemActions actions, PlayerOrders orders)
{
    private readonly ItemActions _actions = actions;
    private readonly PlayerOrders _orders = orders;
    private long _generation;
    private EntityId _carrier;
    private bool _wasCarrierDead;
    private bool _isOfThisPress;

    /// <summary>The item, or the default for none.</summary>
    public EntityId Item { get; private set; }

    /// <summary>How many of a pile, or null for all.</summary>
    public int? Count { get; private set; }

    /// <summary>Who lays it down, as <see cref="MoveItems.By"/>.</summary>
    public EntityId By { get; private set; }

    /// <summary>Whether there is none.</summary>
    public bool IsEmpty => Item == default;

    /// <summary>Is raised when another item, another number of it or none is on the pointer.</summary>
    public event Action? Changed;

    /// <summary>Takes an item onto the pointer, in place of the one that is there, which is let go. Nothing else moves.</summary>
    /// <param name="world">The world.</param>
    /// <param name="by">Who is to lay it down.</param>
    /// <param name="item">The item, wherever it is. Whether it may be moved is asked when it is laid down.</param>
    /// <param name="count">How many of a pile, or null for all.</param>
    /// <returns>Why it cannot be taken, or null.</returns>
    public Refusal? Take(WorldView world, EntityId by, EntityId item, int? count = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (count is { } some)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(some, 1, nameof(count));
        }
        if (!world.Exists(item) || !world.IsItem(item) || world.IsAway(item) || !IsThere(world, by))
        {
            return Refusal.Gone;
        }
        if (item != Item)
        {
            LetGo(world);
        }
        _isOfThisPress = true;
        Set(world, by, item, count);
        return null;
    }

    /// <summary>Puts it back, which moves nothing unless it waits without a cell: then it gets the first free place, or lies on the ground beside whoever has it, see
    /// <see cref="ItemActions.Settle"/>. Call it when what shows the item closes, and before a scene begins that refuses the orders of the player.</summary>
    /// <param name="world">The world of the orders.</param>
    /// <param name="giving">Who gives the order for that, and how.</param>
    public void LetGo(WorldView world, in OrderGiving giving = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        (EntityId item, EntityId by) = (Item, By);
        bool isOfThisWorld = world.Generation == _generation;
        Clear();
        if (item != default && isOfThisWorld && world.Exists(item) && ItemActions.IsWaiting(world, item))
        {
            _actions.Give(_orders, by, ItemActions.Settle(world, by, item), giving);
        }
    }

    /// <summary>Gives all that waits without a cell with somebody a place, but for the item on the pointer. Call it after a load, and when somebody comes back, since nothing shows what
    /// waited then.</summary>
    /// <param name="world">The world of the orders.</param>
    /// <param name="by">Who does it, as <see cref="MoveItems.By"/>.</param>
    /// <param name="holder">Who has it.</param>
    /// <param name="giving">Who gives the orders for that, and how.</param>
    public void Settle(WorldView world, EntityId by, EntityId holder, in OrderGiving giving = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        List<EntityId> held = [];
        world.FindHeld(holder, held);
        foreach (EntityId item in held)
        {
            if (item != Item && ItemActions.IsWaiting(world, item))
            {
                _actions.Give(_orders, by, ItemActions.Settle(world, by, item), giving);
            }
        }
    }

    /// <summary>Lets it go if it is used up or somebody else has it now, if it, whoever has it or whoever was to lay it down is gone or away, if one of them has died, or if another
    /// world was loaded. Call it in each frame.</summary>
    public void Refresh(WorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (IsEmpty)
        {
            return;
        }
        if (world.Generation != _generation || !world.Exists(Item) || !world.IsItem(Item) || world.IsAway(Item) || FindCarrier(world, Item) != _carrier || !IsThere(world, By)
            || (_carrier != default && (world.IsAway(_carrier) || (!_wasCarrierDead && world.IsDead(_carrier)))))
        {
            LetGo(world);
        }
        else if (Count >= world.GetCount(Item))
        {
            Set(Item, null, By);
        }
    }

    /// <summary>What laying it down would do, to show it beforehand, or null if there is none.</summary>
    public ItemAction? Ask(WorldView world, ItemPlace place)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(place);
        return IsEmpty ? null : place.Find(world, _actions, this);
    }

    /// <summary>Tells that the button went down. Call it for each press, also over nothing, and before <see cref="Take"/>.</summary>
    /// <param name="world">The world.</param>
    /// <param name="place">What is under the pointer, or null for nothing that takes items. A place in the world counts only where no window is.</param>
    /// <param name="giving">Who gives the order, and how.</param>
    /// <returns>The answer, or null if the place was not asked.</returns>
    public OrderReply? Press(WorldView world, ItemPlace? place, in OrderGiving giving = default)
    {
        _isOfThisPress = false;
        if (place is null || !place.Takes.HasFlag(ItemPlaceTakes.OnPress) || LayDown(world, place, giving) is not { } reply)
        {
            return null;
        }
        _isOfThisPress = true;
        return reply;
    }

    /// <summary>Tells that the button went up. A click that has taken the item, or has laid down another, does not lay it down at once again.</summary>
    /// <param name="world">The world.</param>
    /// <param name="place">What is under the pointer, as for <see cref="Press"/>.</param>
    /// <param name="isDrag">Whether the pointer has moved since the button went down, such as by <see cref="Selecting.PressTracker"/>.</param>
    /// <param name="giving">Who gives the order, and how.</param>
    /// <returns>The answer, or null if the place was not asked.</returns>
    public OrderReply? Release(WorldView world, ItemPlace? place, bool isDrag, in OrderGiving giving = default) =>
        place is null || !place.Takes.HasFlag(ItemPlaceTakes.OnRelease) || (_isOfThisPress && !isDrag) ? null : LayDown(world, place, giving);

    /// <summary>Lays it down, such as for a key. If it is refused, it stays on the pointer. So does what a pile or an amount has no room for. If one other item has made room for it, that one is on the
    /// pointer afterwards, and lies where this one came from or in the first free place there, or waits without a cell with whoever had it.</summary>
    /// <param name="world">The world of the orders.</param>
    /// <param name="place">Where to.</param>
    /// <param name="giving">Who gives the order, and how.</param>
    /// <returns>The answer, or null if there was none.</returns>
    public OrderReply? LayDown(WorldView world, ItemPlace place, in OrderGiving giving = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(place);
        Refresh(world);
        if (IsEmpty)
        {
            return null;
        }
        if (place is ItemPlace.Person person)
        {
            OrderReply sent = _orders.Give(ItemOrders.HandOver, By, person.OrderFor(this), giving);
            if (sent.Refusal is null)
            {
                Clear();
            }
            return sent;
        }
        ItemAction action = place.Find(world, _actions, this);
        int before = world.GetCount(Item);
        OrderReply reply = _actions.Give(_orders, By, action, giving);
        if (reply.Refusal is null)
        {
            TakeWhatIsLeft(world, action, before);
        }
        return reply;
    }

    internal Refusal? CheckOrder(in HandOverOrder order) => _orders.Check(ItemOrders.HandOver, By, order);

    private void TakeWhatIsLeft(WorldView world, ItemAction action, int before)
    {
        if (action.Others.ToArray() is [var other] && world.Exists(other.Item))
        {
            Set(world, By, other.Item, null);
            return;
        }
        ItemMove move = action.Request.Moves?.FirstOrDefault(move => move.Item == Item) ?? default;
        if (world.Exists(Item) && FindCarrier(world, Item) == _carrier)
        {
            int now = world.GetCount(Item);
            // What an amount has no room for stays where it was.
            bool isLeftByAnAmount = now < before && before - now < (move.Count ?? before)
                && (!move.Joins || (move.From != move.To && (world.TryGetHolder(Item, out EntityId holder) ? holder : default) == move.From));
            bool canLeaveSome = move.Into != default || isLeftByAnAmount || (move.Joins && ItemActions.FindOuter(world, move.To) != _carrier);
            int left = Count is { } part ? part - (before - now) : now;
            if (canLeaveSome && left > 0)
            {
                Set(Item, left < now ? left : null, By);
                return;
            }
        }
        Clear();
    }

    private void Clear() => Set(default, null, default);

    private void Set(WorldView world, EntityId by, EntityId item, int? count)
    {
        _generation = world.Generation;
        _carrier = FindCarrier(world, item);
        _wasCarrierDead = _carrier != default && world.IsDead(_carrier);
        Set(item, count < world.GetCount(item) ? count : null, by);
    }

    private void Set(EntityId item, int? count, EntityId by)
    {
        bool isOther = (item, count, by) != (Item, Count, By);
        (Item, Count, By) = (item, count, by);
        if (isOther)
        {
            Changed?.Invoke();
        }
    }

    private static bool IsThere(WorldView world, EntityId who) => world.Exists(who) && !world.IsAway(who) && !world.IsDead(who);

    // Who has it in the end, also in a bag, or the default for the ground.
    private static EntityId FindCarrier(WorldView world, EntityId item) => world.TryGetHolder(item, out EntityId holder) ? ItemActions.FindOuter(world, holder) : default;
}
