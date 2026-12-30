// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Characters.Equipment;
using Ore.Characters.Inventories;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <content>Reads items and what holds them.</content>
public sealed partial class WorldView
{
    /// <summary>Why items cannot move as asked, or null, such as for the colour under an item that is dragged.</summary>
    [NoAllocation]
    public Refusal? Check(in MoveItems request) => _runner.CheckMoveItems(request);

    /// <summary>Adds what would be paid for a move by <see cref="Items.MoveItems.PaymentBy"/>, such as for the price that a player sees. What does not fit is in it too.</summary>
    /// <param name="request">What is to move.</param>
    /// <param name="payments">Where the payments go.</param>
    /// <returns>Why that one does not let the items move, or null. Whether they could be paid is said by <see cref="Check(in Items.MoveItems)"/>.</returns>
    public Refusal? AskPayment(in MoveItems request, List<Payment> payments)
    {
        ArgumentNullException.ThrowIfNull(payments);
        return _runner.AskPayment(request, payments);
    }

    /// <summary>Whether somebody has a rule with <see cref="IAskPayment"/>, also one that does nothing now, such as a store that is closed. What is taken from them is to be
    /// asked for with <see cref="Items.MoveItems.PaymentBy"/> then.</summary>
    public bool AsksForPayment(EntityId who) => _runner.AsksForPayment(who);

    /// <inheritdoc cref="RuleRunner.CheckRemade"/>
    internal Refusal? CheckRemade(EntityId item, RuleParameters made, List<(EntityId Item, EntityId Holder, GridCell? Cell)>? cells) => _runner.CheckRemade(item, made, cells);

    /// <summary>What an item is taken to be made with while a question is answered, or null for what it is.</summary>
    internal RuleParameters? FindMadeAsIf(EntityId item) => _runner.FindMadeAsIf(item);

    /// <summary>Why an item cannot be charged, or null.</summary>
    [NoAllocation]
    public Refusal? Check(in ChargeItem request) => _runner.CheckChargeItem(request);

    /// <summary>Why one item cannot be poured into another, or null.</summary>
    [NoAllocation]
    public Refusal? Check(in PourItem request) => _runner.CheckPourItem(request);

    /// <summary>Whether something is an item, wherever it is.</summary>
    public bool IsItem(EntityId entity) => Has(entity, _runner.SlotsKind);

    /// <summary>How many things an item stands for, which is more than 1 only for a pile. The one that is opened counts.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to move it in this call.</exception>
    public int GetCount(EntityId item) => TryGet(item, _runner.PileKind, out double left) ? CountOf(item, left) : 1;

    /// <summary>How much is left in an item or in all of a pile, in uses or in what <see cref="ItemUse.Holds"/> counts. Without <see cref="ItemUse"/> each item is
    /// one.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to move it in this call.</exception>
    public double GetLeft(EntityId item) => TryGet(item, _runner.PileKind, out double left) ? left : GetCapacity(item);

    internal bool HasUse(EntityId item) => _runner.HasUse(item);

    internal ItemUse? FindUse(EntityId item) => _runner.FindUse(item);

    internal double GetCapacity(EntityId item) => _runner.CapacityOf(item);

    // What is left of a sum of shares is no item more.
    private const double LeastShare = 1e-6;

    internal int CountOf(EntityId item, double left) => Math.Max(1, (int)Math.Ceiling((left / GetCapacity(item)) - LeastShare));

    /// <summary>Who holds an item, worn or not. Nobody holds one that lies on the ground.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to move it in this call.</exception>
    public bool TryGetHolder(EntityId item, out EntityId holder)
    {
        TryGetTarget(item, _runner.HolderKind, out _);
        holder = IsItem(item) ? _runner.WhereIs(item).Holder : default;
        return holder != default;
    }

    /// <summary>Who has something in the end, through all bags, or itself if nobody holds it.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to move it, or a bag that it is in, in this call.</exception>
    public EntityId GetOutermostHolder(EntityId entity)
    {
        while (TryGetHolder(entity, out EntityId holder))
        {
            entity = holder;
        }
        return entity;
    }

    /// <summary>Where an item lies, if nobody holds it.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to move it in this call.</exception>
    public bool TryGetGround(EntityId item, out NavigationPlace place) => TryGet(item, _runner.GroundKind, out place);

    /// <summary>Where a carried item lies in the grid of its holder, if that has a <see cref="GridRoom"/>.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to move it in this call.</exception>
    public bool TryGetCell(EntityId item, out GridCell cell) => TryGet(item, _runner.CellKind, out cell);

    /// <summary>Finds the first of several holders that has room for an item, such as the main grid of somebody and then the bags that they
    /// wear.</summary>
    /// <param name="item">The item, wherever it is.</param>
    /// <param name="holders">The holders, in the order in which they are tried.</param>
    /// <param name="holder">The one for <see cref="ItemMove.To"/>.</param>
    /// <param name="joins">Whether it may fill piles there, as with <see cref="ItemMove.Joins"/>.</param>
    /// <exception cref="InvalidOperationException">The rule has asked to move items in this call.</exception>
    [NoAllocation]
    public bool TryFindRoom(EntityId item, ReadOnlySpan<EntityId> holders, out EntityId holder, bool joins = false)
    {
        EntityId from = TryGetHolder(item, out EntityId now) ? now : default;
        using RentedList<ItemMove> moves = new();
        moves.List.Add(default);
        foreach (EntityId one in holders)
        {
            moves.List[0] = new(item, from, one) { Joins = joins };
            if (Check(new MoveItems(moves.List)) is null)
            {
                holder = one;
                return true;
            }
        }
        holder = default;
        return false;
    }

    /// <summary>How many of an item a holder has room for, with its piles filled as with <see cref="ItemMove.Joins"/>: all of a pile, a part of it for
    /// <see cref="ItemMove.Count"/>, or 0 if not even one may move, for whatever reason.</summary>
    /// <param name="item">The item, wherever it is.</param>
    /// <param name="holder">Who is to have it.</param>
    /// <param name="by">As <see cref="MoveItems.By"/>.</param>
    /// <exception cref="InvalidOperationException">The rule has asked to move items in this call.</exception>
    [NoAllocation]
    public int CountThatFits(EntityId item, EntityId holder, EntityId by = default)
    {
        EntityId from = TryGetHolder(item, out EntityId now) ? now : default;
        using RentedList<ItemMove> moves = new();
        moves.List.Add(new(item, from, holder) { Joins = true });
        MoveItems request = new(moves.List) { By = by };
        int all = GetCount(item);
        if (Check(request) is null)
        {
            // What an amount has no room for stays where it is, so such a move is not refused.
            return FindPurse(item, holder)?.GetRoom(this) is > 0 and var room ? Math.Min(all, room) : all;
        }
        int fits = 0;
        // One alone tells whether it is about room.
        for (int tried = 1; tried < all; tried = fits + ((all - fits) / 2))
        {
            moves.List[0] = moves.List[0] with { Count = tried };
            if (Check(request) is null)
            {
                fits = tried;
            }
            else if (fits == 0)
            {
                return 0;
            }
            else
            {
                all = tried;
            }
            if (all - fits <= 1)
            {
                break;
            }
        }
        return fits;
    }

    /// <summary>Finds what somebody holds, worn or not. What is inside a bag among it is held by that bag.</summary>
    /// <param name="holder">The holder.</param>
    /// <param name="found">Gets the items in place of what it has, the one that was created first before the others.</param>
    /// <exception cref="InvalidOperationException">The rule has asked to move items in this call.</exception>
    public void FindHeld(EntityId holder, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.FindHeld(holder, found, onlyWorn: false);
    }

    /// <summary>Finds what somebody holds as <see cref="FindHeld"/> does, and all that is inside bags among it, however deep.</summary>
    /// <param name="holder">The holder.</param>
    /// <param name="found">Gets the items in place of what it has. What a bag holds comes behind all that is held beside the bag.</param>
    /// <exception cref="InvalidOperationException">The rule has asked to move items in this call.</exception>
    [NoAllocation]
    public void FindAllHeld(EntityId holder, List<EntityId> found)
    {
        FindHeld(holder, found);
        using RentedList<EntityId> inside = new();
        for (int index = 0; index < found.Count; index++)
        {
            FindHeld(found[index], inside.List);
            foreach (EntityId item in inside.List)
            {
                found.Add(item);
            }
        }
    }

    /// <summary>Who holds an item, and in which slots. Like <see cref="ItemsInUse"/> it does not refuse, since values use it.</summary>
    internal (EntityId Holder, SlotSet Slots) WhereInUse(EntityId item) => _runner.WhereIs(item) is var (holder, slots) ? (holder, slots) : default;

    /// <summary>The items whose rules act for somebody. It does not refuse after the call has asked to move some, since values use it, and one that was
    /// kept could not refuse.</summary>
    internal List<EntityId> ItemsInUse(EntityId wearer) => _runner.ItemsInUse(wearer);

    internal int CountPieces(EntityId wearer, DefinitionId set) => _runner.CountPieces(wearer, set);

    internal bool IsIdleItem(EntityId item) => _runner.IsIdleItem(item);

    /// <summary>The items that somebody wears and that do nothing, since a need fails, each with the reasons. Through <see cref="AsIf{T}(AsIf, Func{WorldView, T})"/> it shows that
    /// before something is put on, taken off or bought.</summary>
    public IReadOnlyList<IdleItem> FindIdleItems(EntityId wearer) => _runner.FindIdleItems(wearer);

    /// <summary>Finds the items that lie near a point. Nothing away is among them.</summary>
    /// <param name="point">The centre, in world coordinates.</param>
    /// <param name="radius">In metres.</param>
    /// <param name="found">Gets the items in place of what it has, the nearest first, and of two as near the one that was created first.
    /// </param>
    /// <exception cref="ArgumentException">The point or the radius is not finite, or the radius is negative.</exception>
    /// <exception cref="InvalidOperationException">The rule has asked to move items in this call.</exception>
    public void FindItemsNear(Vector3 point, float radius, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.FindItemsNear(point, radius, found);
    }

    /// <summary>Plans which items are used up for what is asked for, as <see cref="MoveItems.Takes"/> would do it now. Nothing happens, so it serves
    /// to show it.</summary>
    /// <remarks>All or nothing, and an item counts for one take only. Whoever does it gives before the others of their group, who give in
    /// the order in which they joined. Of each the smallest piles go first, and among equals what was created first. Where two takes want the
    /// same item and one of them can have another, they get both. What holds something is never used up, and what is in it can be.</remarks>
    /// <param name="takes">What is asked for.</param>
    /// <param name="by">Who does it, or the default for nobody.</param>
    /// <param name="plan">Gets the items in place of what it has, each once. It stays empty if something is missing.</param>
    /// <param name="saysWhy">Whether the refusal has what is missing. Without, it has only its kind and is made once for all, for whoever asks
    /// often.</param>
    /// <returns>Why it cannot happen, with all that is missing, or null.</returns>
    /// <exception cref="InvalidOperationException">The rule has asked to move items in this call.</exception>
    public Refusal? PlanTake(IReadOnlyList<ItemTake> takes, EntityId by, List<ItemTaken> plan, bool saysWhy = true)
    {
        ArgumentNullException.ThrowIfNull(takes);
        ArgumentNullException.ThrowIfNull(plan);
        plan.Clear();
        return ItemTaking.Plan(this, takes, by, moves: null, saysWhy, plan);
    }

    /// <summary>How many items a take would find at most, as <see cref="PlanTake"/> chooses them, whatever its own <see cref="ItemTake.Count"/> is.</summary>
    /// <param name="take">What is asked for.</param>
    /// <param name="by">Who does it, or the default for nobody.</param>
    /// <exception cref="InvalidOperationException">The rule has asked to move items in this call.</exception>
    public int CountForTake(in ItemTake take, EntityId by) => ItemTaking.Count(this, take, by);

    internal bool GoesBy(EntityId item, DefinitionId name) => _runner.GoesBy(item, name);

    internal bool CanTake(EntityId item, EntityId by) => _runner.CanTake(item, by);

    /// <summary>Whether the game says that somebody can take an item of another, with <see cref="ItemOptions.CanTake"/>. Without that nobody can.</summary>
    public bool LetsTake(EntityId item, EntityId by) => _runner.AsksWhoTakes && _runner.CanTake(item, by);

    internal bool HoldsSomething(EntityId item) => _runner.HoldsSomething(item);

    /// <summary>The grid in which somebody carries items now, or null if their room is no <see cref="GridRoom"/>, such as for a window that draws it.</summary>
    public ItemGrid? GetGrid(EntityId holder)
    {
        if (_runner.RoomOf(holder) is not GridRoom room)
        {
            return null;
        }
        using RentedList<EntityId> found = new();
        FindHeld(holder, found.List);
        using RentedList<HeldItem> held = new();
        foreach (EntityId item in found.List)
        {
            held.List.Add(new(item, TryGetHolder(item, out EntityId direct) ? direct : default, GetSlots(item)) { Count = GetCount(item) });
        }
        return room.ReadGrid(holder, CollectionsMarshal.AsSpan(held.List), this);
    }

    /// <summary>The cells that an item takes in the grid of somebody, whether they have it or not, or null if it takes none there.</summary>
    public GridSize? GetSizeInGrid(EntityId item, EntityId holder) => _runner.RoomOf(holder) is GridRoom room ? room.ReadSize(item, this) : null;

    internal int GetMostInPile(EntityId item) => _runner.MostInPile(item);

    internal bool HasRules(EntityId item) => _runner.HasRules(item);

    internal bool AreAlike(EntityId item, EntityId other, EntityId holder) => _runner.AreAlike(item, other, holder);
}
