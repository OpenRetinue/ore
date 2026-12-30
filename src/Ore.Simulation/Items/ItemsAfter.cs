// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Characters.Equipment;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Who holds what once some items have moved, while nothing has moved yet.</summary>
internal static class ItemsAfter
{
    public static EntityId FindHolder(EntityId item, IReadOnlyList<ItemMove> moves, WorldView world) =>
        IndexOf(moves, item) is >= 0 and int index ? moves[index].To : world.TryGetHolder(item, out EntityId holder) ? holder : default;

    /// <summary>The index of the first move of an item, or -1.</summary>
    public static int IndexOf(IReadOnlyList<ItemMove> moves, EntityId item)
    {
        for (int index = 0; index < moves.Count; index++)
        {
            if (moves[index].Item == item)
            {
                return index;
            }
        }
        return -1;
    }

    /// <summary>Lists all that somebody has, with what is inside bags.</summary>
    private static void FindAll(EntityId holder, PlannedMoves? plan, WorldView world, List<HeldItem> all)
    {
        using RentedList<EntityId> rented = new();
        List<EntityId> held = rented.List;
        AddHeldBy(holder);
        for (int index = 0; index < all.Count; index++)
        {
            if (!all[index].IsPart)
            {
                AddHeldBy(all[index].Item);
            }
        }

        void AddHeldBy(EntityId one)
        {
            world.FindHeld(one, held);
            foreach (EntityId item in held)
            {
                if (plan?.Stays(item) != false)
                {
                    all.Add(new(item, one, world.GetSlots(item)) { Count = plan?.CountOf(item, isPart: false, world) ?? world.GetCount(item) });
                }
            }
            if (plan is null)
            {
                return;
            }
            foreach (ref readonly PlannedMove place in CollectionsMarshal.AsSpan(plan.Places))
            {
                if (place.Move.To == one)
                {
                    all.Add(new(place.Move.Item, one, place.Move.Slots) { Count = plan.CountOf(place.Move.Item, place.IsPart, world), IsPart = place.IsPart });
                }
            }
        }
    }

    /// <summary>Asks everybody for room whose items change, and whoever holds them in turn.</summary>
    public static Refusal? FindRoom(
        IReadOnlyList<EntityId> holders, Func<WorldView, EntityId, ItemRoom?>? roomOf, WorldView world, ItemPlacing placing,
        IReadOnlyList<ItemMove> moves)
    {
        if (roomOf is null)
        {
            return null;
        }
        using RentedList<EntityId> asked = new();
        for (int index = 0; index < holders.Count; index++)
        {
            for (EntityId holder = holders[index]; holder != default && !asked.List.Contains(holder); holder = FindHolder(holder, moves, world))
            {
                asked.List.Add(holder);
                if (roomOf(world, holder) is not { } room)
                {
                    continue;
                }
                using RentedList<HeldItem> before = new();
                using RentedList<HeldItem> after = new();
                FindAll(holder, null, world, before.List);
                FindAll(holder, placing.Plan, world, after.List);
                RoomChange change = new(world, holder, CollectionsMarshal.AsSpan(before.List), CollectionsMarshal.AsSpan(after.List));
                if (room.Find(change, placing) is { } refusal)
                {
                    return refusal with { Kind = refusal.Kind == default ? ItemRefusals.NoRoom : refusal.Kind };
                }
            }
        }
        return null;
    }
}
