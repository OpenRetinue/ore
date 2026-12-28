// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Something that gets another place: an item as a whole, or a part of a pile, which is an item of its own from then on.</summary>
/// <param name="Move">What was asked for.</param>
/// <param name="IsPart">Whether the rest of the pile stays where it is.</param>
internal readonly record struct PlannedMove(ItemMove Move, bool IsPart)
{
    /// <summary>What has the new place. For a part it is the default while nobody has asked for the move.</summary>
    public EntityId Id => IsPart ? Move.Part : Move.Item;
}

/// <summary>What comes of moves once piles are divided and joined, while nothing has moved yet.</summary>
internal sealed class PlannedMoves
{
    // Most moves are of whole items, and change no number. Without the cast below, [] would be a new list.
    private List<(EntityId Item, bool IsPart, double Left)>? _left;

    private PlannedMoves(int moves) => Places = new(moves);

    /// <summary>What gets another place.</summary>
    public List<PlannedMove> Places { get; }

    /// <summary>What happens, in the order of the request, or null for a plan that only checks.</summary>
    public List<ItemMoved>? Told { get; private init; }

    /// <summary>What is left afterwards, as <see cref="WorldView.GetLeft"/> says it, in each pile in which it changes, or 0 in one that is used up.</summary>
    public IReadOnlyList<(EntityId Item, bool IsPart, double Left)> Left => (IReadOnlyList<(EntityId, bool, double)>?)_left ?? [];

    /// <summary>What is used up, or null for nothing.</summary>
    public List<ItemTaken>? Taken { get; private set; }

    /// <summary>What becomes an amount, or null for nothing.</summary>
    public List<ItemBecameAmount>? Became { get; private set; }

    /// <summary>Why it cannot happen, or null.</summary>
    public Refusal? Refusal { get; private set; }

    /// <summary>One item that gets a place as a whole, such as one that does not exist yet.</summary>
    public static PlannedMoves Of(ItemMove move, double left)
    {
        PlannedMoves plan = new(1);
        plan.Places.Add(new(move, IsPart: false));
        plan.SetLeft(move.Item, isPart: false, left);
        return plan;
    }

    /// <summary>Items that are used up, while nothing moves.</summary>
    public static PlannedMoves Of(IReadOnlyList<ItemTaken> taken, WorldView world)
    {
        PlannedMoves plan = new(0);
        plan.SetCounts(taken, world);
        return plan;
    }

    /// <param name="request">The moves.</param>
    /// <param name="world">The world before them.</param>
    /// <param name="tells">Whether it notes what happens too.</param>
    public static PlannedMoves Plan(in MoveItems request, WorldView world, bool tells)
    {
        IReadOnlyList<ItemMove> moves = request.Moves;
        PlannedMoves plan = new(moves.Count) { Told = tells ? new(moves.Count) : null, Payments = SettledPayments.Of(request, world) };
        if (request.Takes is { Count: > 0 } takes)
        {
            plan.Taken = [];
            plan.Refusal = ItemTaking.Plan(world, takes, request.By, moves, world.SaysWhy, plan.Taken);
            plan.SetCounts(plan.Taken, world);
        }
        for (int index = 0; index < moves.Count && plan.Refusal is null; index++)
        {
            plan.Refusal = plan.Add(moves[index], request, world);
        }
        return plan;
    }

    /// <summary>What is paid.</summary>
    public SettledPayments Payments { get; private init; } = SettledPayments.None;

    /// <summary>Whether an item, or what is left of a pile, is where it was.</summary>
    public bool Stays(EntityId item)
    {
        foreach (ref readonly PlannedMove place in CollectionsMarshal.AsSpan(Places))
        {
            if (place.Move.Item == item && !place.IsPart)
            {
                return false;
            }
        }
        return FindLeft(item, isPart: false) != 0;
    }

    public int CountOf(EntityId item, bool isPart, WorldView world) =>
        FindLeft(item, isPart) is { } left ? world.CountOf(item, left) : world.GetCount(item);

    private double LeftOf(EntityId item, bool isPart, WorldView world) => FindLeft(item, isPart) ?? world.GetLeft(item);

    /// <summary>The identifier of an item, or of the part of it that moves.</summary>
    public EntityId IdOf(EntityId item, bool isPart)
    {
        foreach (PlannedMove place in Places)
        {
            if (isPart && place.IsPart && place.Move.Item == item)
            {
                return place.Id;
            }
        }
        return item;
    }

    /// <summary>Whether something gets more of an amount, as a bag can too.</summary>
    public bool IsPurse(EntityId who)
    {
        for (int index = 0; index < Became?.Count; index++)
        {
            if (Became[index].Of == who)
            {
                return true;
            }
        }
        return false;
    }

    private double? FindLeft(EntityId item, bool isPart)
    {
        for (int index = 0; index < _left?.Count; index++)
        {
            if (_left[index].Item == item && _left[index].IsPart == isPart)
            {
                return _left[index].Left;
            }
        }
        return null;
    }

    // Of a pile the opened one is taken first.
    private void SetCounts(IReadOnlyList<ItemTaken> taken, WorldView world)
    {
        foreach (ItemTaken one in taken)
        {
            SetLeft(one.Item, isPart: false, (world.GetCount(one.Item) - one.Count) * world.GetCapacity(one.Item));
        }
    }

    private void SetLeft(EntityId item, bool isPart, double left)
    {
        _left ??= [];
        int known = _left.FindIndex(one => one.Item == item && one.IsPart == isPart);
        if (known < 0)
        {
            _left.Add((item, isPart, left));
        }
        else
        {
            _left[known] = (item, isPart, left);
        }
    }

    private Refusal? Add(in ItemMove move, in MoveItems request, WorldView world)
    {
        EntityId item = move.Item;
        int all = world.GetCount(item);
        int count = move.Count ?? all;
        if (count > all)
        {
            return Refusal.With("there are not so many", kind: ItemRefusals.NotEnough, about: item);
        }
        if (world.FindPurse(item, move.To) is { } purse)
        {
            int fits = Math.Min(count, purse.GetRoom(world, GetIncome(purse)));
            if (fits < count && request.PaymentBy != default)
            {
                // All of it would be paid for.
                return purse.Full;
            }
            if (fits > 0)
            {
                SetLeft(item, isPart: false, (all - fits) * world.GetCapacity(item));
                (Became ??= []).Add(new(purse.Of, purse.Amount, fits, count - fits, item, move.To, request.By, request.Cause));
                Told?.Add(new ItemMoved(item, move.From, world.GetSlots(item), move.To, default, request.By, request.Cause) { Count = fits, Became = purse.Of, Name = NameOf(item, world) });
                return null;
            }
            // What found no room before can still be moved among those who share the amount.
            if (world.FindPurse(item, move.From) != purse)
            {
                return purse.Full;
            }
        }
        bool isPart = count < all;
        if (isPart && world.HasRules(item))
        {
            return Refusal.With("it has rules of its own, so it stays as it is", kind: ItemRefusals.DoesNotJoin, about: item);
        }
        SlotSet slots = world.GetSlots(item);
        // The full ones leave, and the opened one stays.
        double present = world.GetLeft(item);
        double moving = isPart ? count * world.GetCapacity(item) : present;
        double left = moving;
        if (move.Into != default)
        {
            if (!world.AreAlike(item, move.Into, move.To))
            {
                return Refusal.With("they are not alike", kind: ItemRefusals.DoesNotJoin, about: move.Into);
            }
            Pour(new HeldItem(move.Into, move.To, default), move.Into, move, request);
            // Of what is paid for, nothing stays.
            if (left == moving || (left > 0 && request.PaymentBy != default))
            {
                return Refusal.With("the pile is full", kind: ItemRefusals.NoRoom, about: move.Into);
            }
            // What the pile has no room for stays.
            SetLeft(item, isPart: false, present - (moving - left));
            return null;
        }
        if (move.Joins)
        {
            using RentedList<(HeldItem Pile, EntityId Id)> piles = new();
            FindPiles(move, request.Moves, world, piles.List);
            foreach ((HeldItem pile, EntityId id) in piles.List)
            {
                Pour(pile, id, move, request);
            }
        }
        // One that is empty and stays has nothing to pour.
        bool isPoured = left == 0 && moving > 0;
        if (isPart || isPoured)
        {
            SetLeft(item, isPart: false, present - moving);
        }
        if (!isPoured)
        {
            PlannedMove place = new(move, isPart);
            Places.Add(place);
            if (left != present)
            {
                SetLeft(item, isPart, left);
            }
            Told?.Add(new ItemMoved(item, move.From, slots, move.To, move.Slots, request.By, request.Cause) { Count = world.CountOf(item, left), Became = place.Id, Name = NameOf(item, world) });
        }
        return null;

        void Pour(in HeldItem pile, EntityId id, in ItemMove from, in MoveItems request)
        {
            double before = LeftOf(pile.Item, pile.IsPart, world);
            double poured = Math.Min(left, (world.GetMostInPile(pile.Item) * world.GetCapacity(pile.Item)) - before);
            if (poured > 0)
            {
                left -= poured;
                SetLeft(pile.Item, pile.IsPart, before + poured);
                Told?.Add(new ItemMoved(from.Item, from.From, slots, from.To, world.GetSlots(pile.Item), request.By, request.Cause) { Count = world.CountOf(pile.Item, poured), Became = id, Name = NameOf(from.Item, world) });
            }
        }
    }

    private static DefinitionId NameOf(EntityId item, WorldView world) => world.TryGetName(item, out DefinitionId name) ? name : default;

    // What the same request brings to an amount besides.
    private double GetIncome(Purse purse)
    {
        double sum = Payments.GetSum(purse.Of, purse.Amount);
        for (int index = 0; index < Became?.Count; index++)
        {
            sum += Became[index].Of == purse.Of && Became[index].Amount == purse.Amount ? Became[index].Count : 0;
        }
        return sum;
    }

    // The piles that the new holder carries, also those that come with the same request, the fullest first.
    private void FindPiles(ItemMove move, IReadOnlyList<ItemMove> moves, WorldView world, List<(HeldItem Pile, EntityId Id)> piles)
    {
        using RentedList<EntityId> held = new();
        world.FindHeld(move.To, held.List);
        foreach (EntityId one in held.List)
        {
            if (world.GetSlots(one).IsEmpty && !Moves(moves, one) && world.AreAlike(move.Item, one, move.To))
            {
                AddPile(piles, new HeldItem(one, move.To, default), one, world);
            }
        }
        foreach (ref readonly PlannedMove place in CollectionsMarshal.AsSpan(Places))
        {
            if (place.Move.To == move.To && place.Move.Slots.IsEmpty && world.AreAlike(move.Item, place.Move.Item, move.To))
            {
                AddPile(piles, new HeldItem(place.Move.Item, move.To, default) { IsPart = place.IsPart }, place.Id, world);
            }
        }
    }

    private static bool Moves(IReadOnlyList<ItemMove> moves, EntityId item)
    {
        for (int index = 0; index < moves.Count; index++)
        {
            if (moves[index].Item == item)
            {
                return true;
            }
        }
        return false;
    }

    // Behind those that have as much, so that they keep their order.
    private void AddPile(List<(HeldItem Pile, EntityId Id)> piles, in HeldItem pile, EntityId id, WorldView world)
    {
        double left = LeftOf(pile.Item, pile.IsPart, world);
        int at = piles.Count;
        while (at > 0 && LeftOf(piles[at - 1].Pile.Item, piles[at - 1].Pile.IsPart, world) < left)
        {
            at--;
        }
        piles.Insert(at, (pile, id));
    }
}
