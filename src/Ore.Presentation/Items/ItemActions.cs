// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Characters.Equipment;
using Ore.Characters.Inventories;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Items;
using Ore.Simulation.Loot;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Presentation.Items;

/// <summary>The things that can be done with an item, each as a request and the reason why it is refused, if it is. Nothing moves here and
/// no input is known: a button, a menu, a drag or a key asks for the same action. Whoever gets the answer sends the request.</summary>
public sealed class ItemActions
{
    private const string Self = "self";

    private readonly Equipment? _equipment;
    private readonly Abilities? _abilities;

    /// <param name="equipment">Who can wear what, or null for a game that has none: then an item is put on only in slots that are named.</param>
    /// <param name="abilities">The abilities that items have as their use, or null for a game that has none.</param>
    public ItemActions(Equipment? equipment = null, Abilities? abilities = null)
    {
        (_equipment, _abilities) = (equipment, abilities);
        Kinds = [new(ItemActionNames.Use, FindUse), new(ItemActionNames.SetInto, FindSetInto), new(ItemActionNames.Equip, FindEquip)];
    }

    /// <summary>What a click on an item can mean, for <see cref="Use"/>: at first using it, setting it into something that is worn, and putting it on. The first that the
    /// item is of counts. A game can order them otherwise, leave some out and add its own.</summary>
    public IReadOnlyList<ItemKind> Kinds { get; set; }

    /// <summary>How many pieces may come off for one that is put on, or null for any number that has room.</summary>
    public int? MostComingOff { get; init; }

    /// <summary>Puts an item on. What is in the way comes off, and goes to where the item came from, or else the first free place.</summary>
    /// <param name="world">The world.</param>
    /// <param name="by">Who does it, as <see cref="MoveItems.By"/>.</param>
    /// <param name="wearer">Who is to wear it.</param>
    /// <param name="item">The item, wherever it is.</param>
    /// <param name="into">The slots to take, or null for the first of the ways of <see cref="Equipment.FindWaysToPutOn"/> that works.</param>
    /// <param name="mayWait">Whether the one item that comes off may wait without a cell if there is no room for it, see <see cref="ItemMove.MayWait"/>. Whoever allows it has to
    /// <see cref="Settle"/> it later, as <see cref="CursorItem"/> does.</param>
    /// <param name="count">How many of a pile, or null for all. For a part nothing comes off.</param>
    public ItemAction Equip(WorldView world, EntityId by, EntityId wearer, EntityId item, SlotSet? into = null, bool mayWait = false, int? count = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (into is null && world.TryGetHolder(item, out EntityId holder) && holder == wearer && !world.GetSlots(item).IsEmpty)
        {
            return ItemAction.Refused(ItemActionNames.Equip, item, ItemActionRefusals.Make(ItemActionRefusals.AlreadyWorn, "it is worn there already"));
        }
        IReadOnlyList<WayToWear> ways = into is { } chosen ? [new(chosen, Replaces: true)] : _equipment?.FindWaysToPutOn(world, wearer, item) ?? [];
        return ways.Count == 0
            ? ItemAction.Refused(ItemActionNames.Equip, item, ItemActionRefusals.Make(ItemRefusals.DoesNotFit, "it cannot be worn there"))
            : PutOn(world, ItemActionNames.Equip, by, wearer, item, ways, back: wearer, mayWait, count);
    }

    /// <summary>What a click on an item in the pack does: the action of the first of the <see cref="Kinds"/> that the item is of, also if it is refused. Its name says
    /// what it would do, before anything happens.</summary>
    /// <param name="world">The world.</param>
    /// <param name="user">Who has the item, also in a bag, and uses it.</param>
    /// <param name="item">The item.</param>
    public ItemAction Use(WorldView world, EntityId user, EntityId item)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (CheckPack(world, user, item) is { } refusal)
        {
            return ItemAction.Refused(ItemActionNames.Use, item, refusal);
        }
        foreach (ItemKind kind in Kinds)
        {
            if (kind.Find(world, user, item) is { } action)
            {
                return action;
            }
        }
        return ItemAction.Refused(ItemActionNames.Use, item, ItemActionRefusals.Make(ItemActionRefusals.NoUse, "it is of no use by itself"));
    }

    /// <summary>Does an action as an order of a player, in place of <see cref="ItemAction.Do"/>, so that it is in the list with its answer, also if it was refused before the world was
    /// asked. The use of an item is an <c>abilities:use</c>, and anything else an <c>items:act</c> with the name of the action.</summary>
    /// <param name="orders">The orders of the player.</param>
    /// <param name="who">Who does it, as when the action was made.</param>
    /// <param name="action">The action.</param>
    /// <param name="giving">Who gives the order, and how.</param>
    /// <param name="target">What it is aimed at, for one that <see cref="ItemAction.NeedsTarget"/>.</param>
    public OrderReply Give(PlayerOrders orders, EntityId who, ItemAction action, in OrderGiving giving = default, AbilityTarget? target = null)
    {
        ArgumentNullException.ThrowIfNull(orders);
        ArgumentNullException.ThrowIfNull(action);
        return _abilities is { } abilities && action.Uses is { } use && (target is not null || !action.NeedsTarget)
            ? orders.Give(abilities.UseOrder, who, use with { Target = target ?? use.Target }, giving)
            : orders.Give(ItemActionOrders.Instance, who, new ItemActionOrder(action, target), giving);
    }

    private static Refusal? CheckPack(WorldView world, EntityId user, EntityId item)
    {
        if (!world.Exists(user) || !world.Exists(item) || !world.IsItem(item))
        {
            return Refusal.Gone;
        }
        if (world.IsAway(user))
        {
            return ItemActionRefusals.Make(new("ore:away"), "whoever does it is away");
        }
        if (!world.GetSlots(item).IsEmpty)
        {
            return ItemActionRefusals.Make(ItemActionRefusals.AlreadyWorn, "it is worn there already");
        }
        EntityId at = item;
        while (world.TryGetHolder(at, out EntityId holder) && holder != default)
        {
            if (holder == user)
            {
                return null;
            }
            at = holder;
        }
        return ItemActionRefusals.Make(ItemRefusals.Elsewhere, "it is elsewhere");
    }

    private ItemAction? FindUse(WorldView world, EntityId user, EntityId item)
    {
        if (_abilities is not { } abilities || abilities.FindUse(world, item) is not { } use)
        {
            return null;
        }
        bool needsTarget = !use.Ability.Definition.Targets.Contains(Self);
        return new(ItemActionNames.Use, item, default, abilities.CheckItem(world, user, item, needsTarget ? null : new AbilityTarget(user)))
        {
            NeedsTarget = needsTarget,
            Uses = new AbilityOrder(null, new AbilityTarget(user)) { Item = item, IsOnce = true },
            Order = (now, target) => abilities.UseItem(now, user, item, target ?? new(user), isOnce: true),
        };
    }

    private ItemAction? FindSetInto(WorldView world, EntityId user, EntityId item)
    {
        if (_equipment is not { } equipment || equipment.LayoutOf(world, user) is not { } layout)
        {
            return null;
        }
        List<EntityId> worn = [];
        world.FindWorn(user, worn);
        ItemAction? best = null;
        foreach (EntityId thing in worn.OrderBy(one => world.TryGetWearer(one, out _) ? 0 : 1).ThenBy(one => layout.Slots.IndexOf(equipment.NamesOf(world.GetSlots(one))[0])))
        {
            if (equipment.FindWaysToPutOn(world, thing, item) is { Count: > 0 } ways && best is not { IsPossible: true, Look: ItemLook.Free })
            {
                best = Better(best, PutOn(world, ItemActionNames.SetInto, user, thing, item, ways, back: user));
            }
        }
        return best;
    }

    private ItemAction? FindEquip(WorldView world, EntityId user, EntityId item) =>
        _equipment?.FindWaysToWear(world, user, item) is { Count: > 0 } ? Equip(world, user, user, item) : null;

    // Whatever moves nothing else, then the first that is possible, and of those that are refused the last, whose reason is told.
    private static ItemAction Better(ItemAction? best, ItemAction next) =>
        best is { IsPossible: true } && !(next.IsPossible && !next.Others.Any()) ? best : next;

    private ItemAction PutOn(WorldView world, string name, EntityId by, EntityId wearer, EntityId item, IReadOnlyList<WayToWear> ways, EntityId back, bool mayWait = false, int? count = null)
    {
        bool isPart = IsPart(world, item, count);
        ItemAction? best = null;
        foreach (WayToWear way in ways)
        {
            List<ItemMove> moves = [];
            Equipment.PlanWay(world, wearer, item, way, moves);
            if (moves.Count == 0)
            {
                best ??= ItemAction.Refused(name, item, ItemActionRefusals.Make(ItemActionRefusals.AlreadyWorn, "it is worn there already"));
                continue;
            }
            if (isPart)
            {
                best = Better(best, moves.Exists(move => move.Item != item)
                    ? ItemAction.Refused(name, item, ItemActionRefusals.Make(ItemActionRefusals.NoSwap, "something is worn there"))
                    : Plan(world, name, by, item, [.. moves.Select(move => move with { Count = count })]));
                if (best.IsPossible)
                {
                    return best;
                }
                continue;
            }
            ItemAction action = Plan(world, name, by, item, Reroute(world, by, item, wearer, moves, back));
            if (mayWait && !action.IsPossible && action.Others.ToArray() is [var other] && other.From == wearer)
            {
                action = OrElse(action, Plan(world, name, by, item, [.. action.Request.Moves.Where(move => move.Item == item), Waiting(other.Item, wearer)]));
            }
            if (action.IsPossible && action.Others.Count() > MostComingOff)
            {
                action = ItemAction.Refused(name, item, ItemActionRefusals.Make(ItemActionRefusals.SeveralComeOff, "too much would come off for it"));
            }
            best = Better(best, action);
            if (best.IsPossible && !best.Others.Any())
            {
                return best;
            }
        }
        return best!;
    }

    /// <summary>Takes off what somebody wears. They carry it then.</summary>
    public static ItemAction TakeOff(WorldView world, EntityId by, EntityId wearer, EntityId item)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Plan(world, ItemActionNames.TakeOff, by, item, [new ItemMove(item, wearer, wearer)]);
    }

    /// <summary>Gives an item to a holder: a companion, a chest, somebody who trades, or the grid of the one who has it already.
    /// With a payment it is a purchase or a sale. So it is if the item is taken from somebody who asks for a payment, such as a store, or given to them: then it is called
    /// <see cref="ItemActionNames.Buy"/> or <see cref="ItemActionNames.Sell"/>, and <see cref="MoveItems.Agreed"/> of the request has what is paid, also if it is refused for
    /// want of money or room.</summary>
    /// <param name="world">The world.</param>
    /// <param name="by">Who does it, as <see cref="MoveItems.By"/>.</param>
    /// <param name="item">The item, wherever it is.</param>
    /// <param name="to">Who gets it.</param>
    /// <param name="cell">Where it is to lie in the grid of the receiver, or null for piles of the same that have room and then the first free place. An item that lies there is
    /// swapped, and goes to where this one came from. If it is a pile of the same, this one goes into it as far as there is room, and if it holds the same, this one is poured
    /// into it, see <see cref="Pour"/>.</param>
    /// <param name="payment">What changes hands for it, or null for what the store asks. A trade does not go in exchange, and one with a payment named here
    /// not into a pile on a cell either.</param>
    /// <param name="count">How many of a pile, or null for all. A part does not swap, and neither does what lies on the ground.</param>
    /// <param name="mayWait">Whether one item may wait with the receiver, without a cell, if there is no room for it, as for <see cref="Equip"/>: with a cell the one that is swapped, and
    /// without a cell this one, also if it is bought. Nothing waits with a receiver who asks for a payment.</param>
    public static ItemAction SendTo(
        WorldView world, EntityId by, EntityId item, EntityId to, GridCell? cell = null, Payment? payment = null, int? count = null, bool mayWait = false)
    {
        ArgumentNullException.ThrowIfNull(world);
        EntityId from = world.TryGetHolder(item, out EntityId now) ? now : default;
        ItemMove move = new(item, from, to) { Count = count };
        if (cell is not { } where)
        {
            return Plan(world, ItemActionNames.SendTo, by, item, [move with { Joins = true, MayWait = mayWait && from != to && CanWaitWith(world, by, to) }], payment);
        }
        if (world.GetGrid(to) is not { } grid)
        {
            return ItemAction.Refused(ItemActionNames.SendTo, item, ItemActionRefusals.Make(ItemActionRefusals.NoGrid, "it has no place to put it"));
        }
        if (world.GetSizeInGrid(item, to) is not { } size)
        {
            return Plan(world, ItemActionNames.SendTo, by, item, [move], payment);
        }
        using RentedList<GridOccupant<EntityId>> occupants = new();
        FindOccupants(world, to, occupants.List);
        return PutOn(world, by, move, grid, occupants.List, size, where, payment, mayWait);
    }

    private static ItemAction PutOn(
        WorldView world, EntityId by, ItemMove move, ItemGrid grid, List<GridOccupant<EntityId>> occupants, GridSize size, GridCell where, Payment? payment,
        bool mayWait)
    {
        (EntityId item, EntityId from, EntityId to) = (move.Item, move.From, move.To);
        bool isPart = IsPart(world, item, move.Count);
        Landing<EntityId> landing = GridLanding.Find(grid, CollectionsMarshal.AsSpan(occupants), isPart ? default : item, size, where);
        switch (landing.Kind)
        {
            case LandingKind.Outside:
                return ItemAction.Refused(ItemActionNames.SendTo, item, ItemActionRefusals.Make(ItemActionRefusals.Outside, "it sticks out of the grid"));
            case LandingKind.CoversSeveral:
                return ItemAction.Refused(ItemActionNames.SendTo, item, ItemActionRefusals.Make(ItemActionRefusals.CoversSeveral, "it covers two items"));
            case LandingKind.Free:
                return Plan(world, ItemActionNames.SendTo, by, item, [move with { Cell = where }], payment);
        }
        if (payment is null && landing.Covered != item)
        {
            ItemAction joined = Plan(world, ItemActionNames.SendTo, by, item, [move with { Into = landing.Covered }]);
            if (joined.IsPossible)
            {
                return joined;
            }
            if (!isPart && Pour(world, by, item, landing.Covered) is { IsPossible: true } poured)
            {
                return poured;
            }
        }
        // From the ground there is no holder to swap with.
        if (payment is not null || isPart || from == default || FindTrade(world, by, [move]) is not null)
        {
            return ItemAction.Refused(ItemActionNames.SendTo, item, ItemActionRefusals.Make(ItemActionRefusals.NoSwap, "something lies there"));
        }
        ItemAction? first = null;
        foreach ((SlotSet slots, GridCell? cellBack) in Places(world, item, from))
        {
            ItemAction action = Plan(
                world,
                ItemActionNames.SendTo,
                by,
                item,
                [move with { Cell = where }, new ItemMove(landing.Covered, to, from) { Slots = slots, Cell = cellBack }]);
            if (action.IsPossible)
            {
                return action;
            }
            first ??= action;
        }
        return mayWait && CanWaitWith(world, by, to)
            ? OrElse(first!, Plan(world, ItemActionNames.SendTo, by, item, [move with { Cell = where }, Waiting(landing.Covered, to)]))
            : first!;
    }

    private static bool CanWaitWith(WorldView world, EntityId by, EntityId holder) => holder == by || !world.AsksForPayment(FindOuter(world, holder));

    // Of two that are refused the first says why.
    private static ItemAction OrElse(ItemAction first, ItemAction second) => second.IsPossible ? second : first;

    private static ItemMove Waiting(EntityId item, EntityId holder) => new(item, holder, holder) { MayWait = true };

    /// <summary>Whether somebody carries an item in a grid without a cell for it, so that no grid shows it. It counts as held in all else.</summary>
    public static bool IsWaiting(WorldView world, EntityId item)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.TryGetHolder(item, out EntityId holder) && world.GetSlots(item).IsEmpty && !world.TryGetCell(item, out _) && world.GetSizeInGrid(item, holder) is not null;
    }

    /// <summary>Gives an item that <see cref="IsWaiting"/> the first free place, or else lays it on the ground beside whoever has it, where the one who does it can get to.</summary>
    /// <param name="world">The world.</param>
    /// <param name="by">Who does it, as <see cref="MoveItems.By"/>.</param>
    /// <param name="item">The item.</param>
    public static ItemAction Settle(WorldView world, EntityId by, EntityId item)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!IsWaiting(world, item) || !world.TryGetHolder(item, out EntityId holder))
        {
            return ItemAction.Refused(ItemActionNames.Settle, item, ItemActionRefusals.Make(ItemRefusals.Elsewhere, "it does not wait for a place"));
        }
        ItemAction inGrid = Plan(world, ItemActionNames.Settle, by, item, [new ItemMove(item, holder, holder)]);
        if (inGrid.IsPossible || world.IsAway(FindOuter(world, holder)))
        {
            return inGrid;
        }
        return LootScatter.TryFindFreeBeside(world, holder, out NavigationPlace beside, by) || LootScatter.TryFindFreeBeside(world, by, out beside)
            ? OrElse(inGrid, Plan(world, ItemActionNames.Settle, by, item, [new ItemMove(item, holder, default) { Place = beside }]))
            : inGrid;
    }

    /// <summary>Pours an item into another that holds the same, as <see cref="PourItem"/> says. <see cref="SendTo"/> gives this too, for a cell on which such a one lies.</summary>
    /// <param name="world">The world.</param>
    /// <param name="by">Who does it, as <see cref="PourItem.By"/>.</param>
    /// <param name="from">The item that is poured out.</param>
    /// <param name="into">The item that is filled.</param>
    public static ItemAction Pour(WorldView world, EntityId by, EntityId from, EntityId into)
    {
        ArgumentNullException.ThrowIfNull(world);
        PourItem request = new(from, into) { By = by };
        return new(ItemActionNames.Pour, from, default, world.Check(request))
        {
            IsPouring = true,
            Order = (now, _) =>
            {
                Refusal? since = now.Check(request);
                if (since is null)
                {
                    now.PourItem(request);
                }
                return since;
            },
        };
    }

    /// <summary>Lays an item on the ground.</summary>
    /// <param name="world">The world.</param>
    /// <param name="by">Who does it, as <see cref="MoveItems.By"/>.</param>
    /// <param name="item">The item, which somebody holds.</param>
    /// <param name="place">Where it is to lie.</param>
    /// <param name="count">How many of a pile, or null for all.</param>
    public static ItemAction Drop(WorldView world, EntityId by, EntityId item, NavigationPlace place, int? count = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.TryGetHolder(item, out EntityId from))
        {
            return ItemAction.Refused(ItemActionNames.Drop, item, ItemActionRefusals.Make(ItemRefusals.Elsewhere, "it is not held"));
        }
        return Plan(world, ItemActionNames.Drop, by, item, [new ItemMove(item, from, default) { Place = place, Count = count }]);
    }

    /// <summary>Finds the cells of a holder's grid where an item could be put, free, in a pile or by swapping. It asks the world for each cell, so it is for the
    /// beginning of a drag and not for each frame.</summary>
    /// <param name="world">The world.</param>
    /// <param name="by">Who does it, as <see cref="MoveItems.By"/>.</param>
    /// <param name="item">The item, wherever it is.</param>
    /// <param name="to">Who would get it.</param>
    /// <param name="found">Gets the cells in place of what it has.</param>
    /// <param name="count">How many of a pile, or null for all.</param>
    /// <param name="mayWait">As for <see cref="SendTo"/>. It is true for the item of a <see cref="CursorItem"/>.</param>
    public static void FindPlaces(WorldView world, EntityId by, EntityId item, EntityId to, List<GridCell> found, int? count = null, bool mayWait = false)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        if (world.GetGrid(to) is not { } grid || world.GetSizeInGrid(item, to) is not { } size)
        {
            return;
        }
        using RentedList<GridOccupant<EntityId>> occupants = new();
        FindOccupants(world, to, occupants.List);
        ItemMove move = new(item, world.TryGetHolder(item, out EntityId now) ? now : default, to) { Count = count };
        EntityId carried = IsPart(world, item, count) ? default : item;
        GridLanding.FindPlaces(grid, CollectionsMarshal.AsSpan(occupants.List), carried, size, found);
        PlaceQuestions questions = new(world, by, move, isPart: carried == default, mayWait);
        int kept = 0;
        for (int index = 0; index < found.Count; index++)
        {
            GridCell cell = found[index];
            if (questions.CanPut(GridLanding.Find(grid, CollectionsMarshal.AsSpan(occupants.List), carried, size, cell), cell))
            {
                found[kept++] = cell;
            }
        }
        found.RemoveRange(kept, found.Count - kept);
    }

    // Whether PutOn finds something for a cell. What is the same for all cells is found once, and the world is asked for each, since a game can refuse one.
    private sealed class PlaceQuestions
    {
        private readonly WorldView _world;
        private readonly ItemMove _move;
        private readonly bool _isPart;
        private readonly bool _mayWait;
        private readonly MoveItems _alone;
        private readonly MoveItems _exchange;
        private readonly ItemMove[] _one;
        private readonly ItemMove[] _two;
        private readonly (SlotSet Slots, GridCell? Cell)[] _back;

        public PlaceQuestions(WorldView world, EntityId by, ItemMove move, bool isPart, bool mayWait)
        {
            (_world, _move, _isPart) = (world, move, isPart);
            (_one, _two) = ([move], [move, default]);
            EntityId store = FindTrade(world, by, _one)?.Store ?? default;
            (_alone, _exchange) = (new(_one) { By = by, PaymentBy = store }, new(_two) { By = by });
            _back = isPart || move.From == default || store != default ? [] : [.. Places(world, move.Item, move.From)];
            _mayWait = mayWait && _back.Length > 0 && CanWaitWith(world, by, move.To);
        }

        public bool CanPut(Landing<EntityId> landing, GridCell cell)
        {
            if (landing.Kind == LandingKind.Free)
            {
                return CanMove(_move with { Cell = cell });
            }
            EntityId covered = landing.Covered;
            if (covered != _move.Item
                && (CanMove(_move with { Into = covered }) || (!_isPart && _world.Check(new PourItem(_move.Item, covered) { By = _alone.By }) is null)))
            {
                return true;
            }
            foreach ((SlotSet slots, GridCell? cellBack) in _back)
            {
                if (CanExchange(cell, new ItemMove(covered, _move.To, _move.From) { Slots = slots, Cell = cellBack }))
                {
                    return true;
                }
            }
            return _mayWait && CanExchange(cell, Waiting(covered, _move.To));
        }

        private bool CanMove(in ItemMove move)
        {
            _one[0] = move;
            return _world.Check(_alone) is null;
        }

        private bool CanExchange(GridCell cell, in ItemMove other)
        {
            (_two[0], _two[1]) = (_move with { Cell = cell }, other);
            return _world.Check(_exchange) is null;
        }
    }

    private static bool IsPart(WorldView world, EntityId item, int? count) => count < world.GetCount(item);

    private static ItemAction Plan(WorldView world, string name, EntityId by, EntityId item, IReadOnlyList<ItemMove> moves, Payment? payment = null)
    {
        MoveItems request = new(moves) { By = by, Payments = payment is { } pay ? [pay] : null };
        if (payment is null && FindTrade(world, by, moves) is { } trade)
        {
            name = trade.Name;
            request = request with { PaymentBy = trade.Store };
            List<Payment> asked = [];
            if (world.AskPayment(request, asked) is null)
            {
                request = request with { Agreed = asked };
            }
        }
        return new(name, item, request, world.Check(request));
    }

    // The first who asks for a payment for what is taken from them or given to them. Nobody pays for what is their own.
    private static (string Name, EntityId Store)? FindTrade(WorldView world, EntityId by, IReadOnlyList<ItemMove> moves)
    {
        foreach (ItemMove move in moves)
        {
            (EntityId from, EntityId to) = (FindOuter(world, move.From), FindOuter(world, move.To));
            if (from == to)
            {
                continue;
            }
            if (from != by && world.AsksForPayment(from))
            {
                return (ItemActionNames.Buy, from);
            }
            if (to != by && world.AsksForPayment(to))
            {
                return (ItemActionNames.Sell, to);
            }
        }
        return null;
    }

    internal static EntityId FindOuter(WorldView world, EntityId holder)
    {
        while (world.Exists(holder) && world.IsItem(holder) && world.TryGetHolder(holder, out EntityId outer))
        {
            holder = outer;
        }
        return holder;
    }

    private static void FindOccupants(WorldView world, EntityId holder, List<GridOccupant<EntityId>> found)
    {
        using RentedList<EntityId> held = new();
        world.FindHeld(holder, held.List);
        foreach (EntityId one in held.List)
        {
            if (world.TryGetHolder(one, out EntityId at) && at == holder && world.GetSlots(one).IsEmpty && world.TryGetCell(one, out GridCell cell)
                && world.GetSizeInGrid(one, holder) is { } size)
            {
                found.Add(new(one, new(cell.Column, cell.Row, size)));
            }
        }
    }

    // Where an item that makes room goes: first where the other one came from, then wherever there is room.
    private static IEnumerable<(SlotSet Slots, GridCell? Cell)> Places(WorldView world, EntityId item, EntityId holder)
    {
        if (world.TryGetHolder(item, out EntityId at) && at == holder)
        {
            SlotSet slots = world.GetSlots(item);
            if (!slots.IsEmpty)
            {
                yield return (slots, null);
            }
            else if (world.TryGetCell(item, out GridCell cell))
            {
                yield return (default, cell);
            }
        }
        yield return (default, null);
    }

    private static List<ItemMove> Reroute(WorldView world, EntityId by, EntityId item, EntityId wearer, List<ItemMove> moves, EntityId back)
    {
        List<ItemMove> best = [.. moves.Select(move => move.Item != item && move.From == wearer && move.To == wearer && move.Slots.IsEmpty ? move with { To = back } : move)];
        for (int index = 0; index < moves.Count; index++)
        {
            ItemMove other = best[index];
            if (other.Item == item || other.From != wearer || other.To != back || !other.Slots.IsEmpty)
            {
                continue;
            }
            foreach ((SlotSet slots, GridCell? cell) in Places(world, item, back).Where(place => place != (default, null)))
            {
                List<ItemMove> tried = [.. best];
                tried[index] = other with { Slots = slots, Cell = cell };
                if (world.Check(new MoveItems(tried) { By = by }) is null)
                {
                    best = tried;
                    break;
                }
            }
        }
        return best;
    }
}
