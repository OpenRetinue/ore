// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

internal sealed class MoveItemsOperation(
    ItemOptions? options, LinkKind holder, StateKind<ulong> slots, StateKind<NavigationPlace> ground, StateKind<float> facing, StateKind<GridCell> cell, StateKind<double> pile)
    : Operation<MoveItems, ItemsMoved>
{
    private readonly StateKind<GridCell> _cell = cell;
    private readonly StateKind<double> _pile = pile;
    private readonly ItemOptions? _options = options;
    private readonly LinkKind _holder = holder;
    private readonly StateKind<ulong> _slots = slots;
    private readonly StateKind<NavigationPlace> _ground = ground;
    private readonly StateKind<float> _facing = facing;

    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in MoveItems request, OperationScope scope)
    {
        for (int index = 0; index < request.Moves.Count; index++)
        {
            ItemMove move = request.Moves[index];
            scope.AddTarget(move.Item);
            scope.AllowChange(move.Item, _holder);
            scope.AllowChange(move.Item, _slots);
            scope.AllowChange(move.Item, _ground);
            scope.AllowChange(move.Item, _facing);
            scope.AllowChange(move.Item, _cell);
            scope.AllowChange(move.Item, _pile);
            if (move.Into != default)
            {
                scope.AddTarget(move.Into);
                scope.AllowChange(move.Into, _pile);
            }
        }
        using RentedList<EntityId> holders = new();
        FindHolders(request, holders.List);
        foreach (EntityId holder in holders.List)
        {
            scope.AddTarget(holder);
        }
        for (int index = 0; index < request.Moves.Count; index++)
        {
            scope.AllowPurse(request.Moves[index].Item, request.Moves[index].To);
        }
        IReadOnlyList<Payment> payments = request.Payments ?? [];
        for (int index = 0; index < payments.Count; index++)
        {
            Payment payment = payments[index];
            foreach (EntityId who in (ReadOnlySpan<EntityId>)[payment.From, payment.To])
            {
                if (who != default)
                {
                    scope.AddTarget(who);
                    scope.AllowChange(who, payment.Amount);
                }
            }
        }
        scope.AllowAskedPayments(request);
        for (int index = 0; index < request.Takes?.Count; index++)
        {
            if (request.Takes[index].From != default)
            {
                scope.AddTarget(request.Takes[index].From);
            }
        }
        scope.SetSource(request.By);
    }

    protected internal override Refusal? Check(in MoveItems request, WorldView world)
    {
        if (request.Moves.Count == 0 && request.Takes is not { Count: > 0 })
        {
            return Mistake("no item is to move");
        }
        return CheckPlaces(request.Moves, world) ?? CheckFit(request.Moves, world) ?? CheckWearing(request.Moves, world)
            ?? CheckRoom(request, world) ?? SettledPayments.Of(request, world).Refusal;
    }

    /// <summary>Why items cannot be where they are to be, whoever wants them there, or null.</summary>
    internal static Refusal? CheckPlaces(IReadOnlyList<ItemMove> moves, WorldView world)
    {
        for (int index = 0; index < moves.Count; index++)
        {
            ItemMove move = moves[index];
            if (CheckMove(move, moves, world) is { } refusal)
            {
                return refusal;
            }
        }
        return CheckSlots(moves, world);
    }

    private Refusal? CheckRoom(in MoveItems request, WorldView world)
    {
        // Without rooms and piles nothing is left to find out.
        bool isPlain = _options?.RoomOf is null && request.Takes is not { Count: > 0 };
        for (int index = 0; isPlain && index < request.Moves.Count; index++)
        {
            isPlain = request.Moves[index] is { Count: null, Joins: false } move && move.Into == default && world.FindPurse(move.Item, move.To) is null;
        }
        return isPlain ? null : FindRoom(request, world, PlacingOf(request, world, tells: false));
    }

    private Refusal? FindRoom(in MoveItems request, WorldView world, ItemPlacing placing)
    {
        if (placing.Plan.Refusal is not null || _options?.RoomOf is not { } roomOf)
        {
            return placing.Plan.Refusal;
        }
        using RentedList<EntityId> holders = new();
        FindHolders(request, holders.List);
        for (int index = 0; index < placing.Plan.Taken?.Count; index++)
        {
            holders.List.Add(placing.Plan.Taken[index].From);
        }
        return ItemsAfter.FindRoom(holders.List, roomOf, world, placing, request.Moves);
    }

    protected internal override ItemsMoved Resolve(in MoveItems request, OperationRolls rolls)
    {
        ItemPlacing placing = PlacingOf(request, rolls.World, tells: true);
        FindRoom(request, rolls.World, placing);
        return new(placing.Plan.Told!) { Plan = placing.Plan, Cells = placing.Cells };
    }

    protected internal override bool CanBeReplaced(in ItemsMoved outcome) => false;

    protected internal override void Apply(in MoveItems request, in ItemsMoved outcome, OperationChanges changes)
    {
        using RentedList<EntityId> holders = new();
        FindHolders(request, holders.List);
        foreach (EntityId holder in holders.List)
        {
            changes.HoldCutsOf(holder);
        }
        PlannedMoves plan = outcome.Plan!;
        changes.HoldCutsOf(outcome.Taken);
        // All leave before the first arrives, or two bags that change places would be in each other for a moment.
        for (int index = 0; index < plan.Places.Count; index++)
        {
            (ItemMove move, bool isPart) = plan.Places[index];
            if (isPart)
            {
                continue;
            }
            changes.NoteHolder(move.From);
            changes.Clear(move.Item, _holder);
            changes.Clear(move.Item, _ground);
            changes.Clear(move.Item, _facing);
            changes.Clear(move.Item, _cell);
            changes.EndWithHolder(move, request.PaymentBy);
        }
        for (int index = 0; index < plan.Places.Count; index++)
        {
            (ItemMove move, bool isPart) = plan.Places[index];
            if (isPart)
            {
                changes.TakeFromPile(move, request.PaymentBy);
                continue;
            }
            changes.Set(move.Item, _slots, move.Slots.Bits);
            if (move.Place is { } place)
            {
                changes.Set(move.Item, _ground, place);
                if (move.Facing != 0)
                {
                    changes.Set(move.Item, _facing, Turning.Normalize(move.Facing));
                }
                if (changes.World.IsAway(move.Item))
                {
                    changes.SetAway(move.Item, isAway: false);
                }
            }
            else
            {
                changes.Link(move.Item, _holder, move.To);
            }
            changes.UpdateIndex(move.Item);
        }
        for (int index = 0; index < plan.Places.Count; index++)
        {
            PlannedMove place = plan.Places[index];
            changes.UpdateUse(place.Id);
            changes.NoteHolder(place.Move.To);
        }
        changes.JoinMemories(outcome.Moves, plan, request.PaymentBy);
        changes.SetCounts(plan);
        for (int index = 0; index < outcome.Moves.Count; index++)
        {
            ItemMoved moved = outcome.Moves[index];
            EntityId who = moved.To != default ? moved.To : moved.From;
            changes.NoteGround(moved.Item, who);
            if (changes.World.IsItem(moved.Became))
            {
                changes.NoteGround(moved.Became, who);
            }
        }
        foreach ((EntityId item, _, GridCell? cell) in outcome.Cells ?? [])
        {
            changes.SetCell(item, cell);
        }
        foreach ((EntityId who, Amount amount, double by) in plan.Payments.Sums)
        {
            changes.Change(who, amount, by);
        }
        for (int index = 0; index < plan.Became?.Count; index++)
        {
            changes.Change(plan.Became[index].Of, plan.Became[index].Amount, plan.Became[index].Count);
        }
        foreach (PlannedMove place in plan.Places)
        {
            changes.EmptyLater(place.Id);
        }
    }

    protected internal override void Tell(in MoveItems request, in ItemsMoved outcome, OperationEvents events)
    {
        for (int index = 0; index < outcome.Moves.Count; index++)
        {
            ItemMoved moved = outcome.Moves[index];
            events.Tell(moved.Item, moved);
        }
        using RentedList<EntityId> holders = new();
        FindHolders(request, holders.List);
        foreach (EntityId holder in holders.List)
        {
            events.Tell(holder, new ItemsChanged(holder, request.By, request.Cause));
        }
        for (int index = 0; index < outcome.Became.Count; index++)
        {
            events.Tell(outcome.Became[index].Of, outcome.Became[index]);
        }
        for (int index = 0; index < outcome.Paid.Count; index++)
        {
            AmountPaid paid = outcome.Paid[index];
            foreach (EntityId who in (ReadOnlySpan<EntityId>)[paid.From, paid.To])
            {
                if (who != default)
                {
                    events.Tell(who, paid);
                }
            }
        }
        if (request.PaymentBy != default)
        {
            events.Tell(request.PaymentBy, new ItemsTraded(request.PaymentBy, request.By, outcome.Moves, outcome.PaidAsAsked(request)));
        }
        events.TellTaken(outcome.Taken, request.By, request.Cause, holders.List);
        // Whoever carries a bag of the request can have other cells for what they carry.
        foreach ((_, EntityId holder, _) in outcome.Cells ?? [])
        {
            events.TellItemsChanged(holder, request.By, request.Cause, holders.List);
        }
    }

    private static void FindHolders(in MoveItems request, List<EntityId> holders)
    {
        for (int index = 0; index < request.Moves.Count; index++)
        {
            ItemMove move = request.Moves[index];
            foreach (EntityId holder in (ReadOnlySpan<EntityId>)[move.From, move.To])
            {
                if (holder != default && !holders.Contains(holder))
                {
                    holders.Add(holder);
                }
            }
        }
    }

    private static Refusal? CheckMove(in ItemMove move, IReadOnlyList<ItemMove> moves, WorldView world)
    {
        EntityId item = move.Item;
        if (!world.IsItem(item))
        {
            return Mistake("it is not an item", item);
        }
        if (CountOf(moves, item) > 1)
        {
            return Mistake("an item is to move twice", item);
        }
        if (move.Wear)
        {
            bool isWorn = move.From == move.To && world.IsItem(item) && !world.GetSlots(item).IsEmpty;
            return Refusal.With(isWorn ? "it is worn already" : "it cannot be worn there", kind: isWorn ? new("ore:same-as-present") : ItemRefusals.DoesNotFit, about: item);
        }
        if (move.To == default
            ? move.Place is not { } place || !BodyBounds.IsFinite(place.Position) || !float.IsFinite(move.Facing) || !move.Slots.IsEmpty
            : move.Place is not null || !world.CanHold(move.To, move.Slots) || (move.Cell is not null && !move.Slots.IsEmpty))
        {
            return Mistake("it cannot be there", item);
        }
        if (move.Count < 1 || ((move.Joins || move.Into != default) && (move.To == default || !move.Slots.IsEmpty || move.Cell is not null)))
        {
            return Mistake("so many cannot go there", item);
        }
        bool isKept = move.From == move.To;
        if (move.MayWait
            && (move.To == default || move.Cell is not null || move.Into != default || !move.Slots.IsEmpty || (isKept && move is not { Count: null, Joins: false })))
        {
            return Mistake("it cannot wait for a cell there", item);
        }
        if (move.Into != default
            && (CountOf(moves, move.Into) > 0 || !world.IsItem(move.Into) || !world.TryGetHolder(move.Into, out EntityId into) || into != move.To))
        {
            return Refusal.With("the pile is elsewhere", kind: ItemRefusals.Elsewhere, about: move.Into);
        }
        if ((world.TryGetHolder(item, out EntityId holder) ? holder : default) != move.From)
        {
            return Refusal.With("it is elsewhere", kind: ItemRefusals.Elsewhere, about: item);
        }
        // Every loop has an item that moves in it, and is found with that one at the latest.
        EntityId around = move.To;
        for (int moved = 0; around != default && moved <= moves.Count; moved += CountOf(moves, around) > 0 ? 1 : 0)
        {
            if (around == item)
            {
                return Mistake("it cannot be inside itself", item);
            }
            around = ItemsAfter.FindHolder(around, moves, world);
        }
        return null;
    }

    private static Refusal? CheckSlots(IReadOnlyList<ItemMove> moves, WorldView world)
    {
        List<EntityId> worn = [];
        for (int index = 0; index < moves.Count; index++)
        {
            ItemMove move = moves[index];
            if (move.Slots.IsEmpty)
            {
                continue;
            }
            for (int earlier = 0; earlier < index; earlier++)
            {
                if (moves[earlier].To == move.To && moves[earlier].Slots.Overlaps(move.Slots))
                {
                    return Mistake("two items are to take the same slot", move.Item);
                }
            }
            world.FindWorn(move.To, worn);
            foreach (EntityId other in worn)
            {
                if (world.GetSlots(other).Overlaps(move.Slots) && !Leaves(moves, other, world))
                {
                    return Refusal.With("something else is worn there", kind: ItemRefusals.SlotTaken, about: other);
                }
            }
        }
        return null;
    }

    private static Refusal? CheckFit(IReadOnlyList<ItemMove> moves, WorldView world)
    {
        for (int index = 0; index < moves.Count; index++)
        {
            ItemMove move = moves[index];
            bool changes = move.From != move.To || world.GetSlots(move.Item) != move.Slots;
            if (changes && world.CheckFit(move.To, move.Item, move.Slots) is { } refusal)
            {
                return refusal;
            }
        }
        return null;
    }

    private Refusal? CheckWearing(IReadOnlyList<ItemMove> moves, WorldView world)
    {
        if (_options?.CanWear is not { } canWear)
        {
            return null;
        }
        for (int index = 0; index < moves.Count; index++)
        {
            ItemMove move = moves[index];
            bool isPutOn = !move.Slots.IsEmpty && (move.From != move.To || world.GetSlots(move.Item).IsEmpty);
            if (isPutOn && canWear(world, move.To, move.Item, move.Slots) is { } refusal)
            {
                return NotToBeWorn(refusal, move.Item);
            }
        }
        return null;
    }

    /// <summary>What the game says against an item that is worn, with a kind if it names none.</summary>
    internal static Refusal NotToBeWorn(Refusal refusal, EntityId item) => refusal with
    {
        Kind = refusal.Kind == default ? ItemRefusals.Requirement : refusal.Kind,
        About = refusal.About == default ? item : refusal.About,
    };

    // A pile of which some stay is still worn.
    private static bool Leaves(IReadOnlyList<ItemMove> moves, EntityId item, WorldView world)
    {
        for (int index = 0; index < moves.Count; index++)
        {
            if (moves[index].Item == item)
            {
                return moves[index].Into == default && !(moves[index].Count < world.GetCount(item));
            }
        }
        return false;
    }

    private static int CountOf(IReadOnlyList<ItemMove> moves, EntityId item)
    {
        int count = 0;
        for (int index = 0; index < moves.Count; index++)
        {
            if (moves[index].Item == item)
            {
                count++;
            }
        }
        return count;
    }

    // Items move when a player or a rule moves them, not at every step.
    [IgnoreAllocation]
    private static ItemPlacing PlacingOf(in MoveItems request, WorldView world, bool tells) => new(PlannedMoves.Plan(request, world, tells));

    // Made only for a mistake in what the game asks for.
    [IgnoreAllocation]
    private static Refusal Mistake(string reason, EntityId about = default, object? subject = null) =>
        new(reason) { IsMistake = true, About = about, Subject = subject };
}
