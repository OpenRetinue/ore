// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Chooses which items are used up for what is asked for.</summary>
/// <remarks>Each take gets its items in a fixed order. One that finds too few has those before it give up items for which there is something else,
/// which is the search for augmenting paths of a flow. So a take is short only if no choice could meet it and all before it.</remarks>
internal static class ItemTaking
{
    private const int None = -1;

    private readonly record struct Pile(EntityId Item, EntityId Holder, EntityId Owner, bool IsWorn, int Count, bool IsOpened);

    private static readonly Refusal NotEnough = new("there are not enough items") { Kind = ItemRefusals.NotEnoughItems };

    /// <param name="world">The world before it.</param>
    /// <param name="takes">What is asked for.</param>
    /// <param name="by">Who does it, whose items go before those of others in their group.</param>
    /// <param name="moves">What moves in the same request, which stays out of it, or null.</param>
    /// <param name="saysWhy">Whether the refusal names what is missing.</param>
    /// <param name="plan">Gets the items after what it has, each once. If something is missing it gets nothing.</param>
    [NoAllocation]
    public static Refusal? Plan(
        WorldView world, IReadOnlyList<ItemTake> takes, EntityId by, IReadOnlyList<ItemMove>? moves, bool saysWhy, List<ItemTaken> plan)
    {
        for (int index = 0; index < takes.Count; index++)
        {
            if (takes[index].Count < 0)
            {
                return Refusal.Mistake("nobody can take {Number} items", number: takes[index].Count);
            }
        }
        using RentedList<Pile> found = new();
        FindPiles(world, takes, by, moves, found.List);
        ReadOnlySpan<Pile> piles = CollectionsMarshal.AsSpan(found.List);
        using RentedList<bool> fitList = new();
        using RentedList<int> givenList = new();
        using RentedList<int> leftList = new();
        using RentedList<int> shortList = new();
        Span<bool> fits = Rent(fitList.List, takes.Count * piles.Length);
        Span<int> given = Rent(givenList.List, takes.Count * piles.Length);
        Span<int> left = Rent(leftList.List, piles.Length);
        Span<int> shortBy = Rent(shortList.List, takes.Count);
        for (int pile = 0; pile < piles.Length; pile++)
        {
            left[pile] = piles[pile].Count;
            for (int take = 0; take < takes.Count; take++)
            {
                fits[(take * piles.Length) + pile] = Fits(world, takes[take], piles[pile]);
            }
        }
        bool isEnough = true;
        for (int take = 0; take < takes.Count; take++)
        {
            int missing = takes[take].Count;
            // What is worn has a round of its own if it comes last.
            for (int round = takes[take].WornLast ? 0 : 1; round < 2; round++)
            {
                for (int pile = 0; pile < piles.Length && missing > 0; pile++)
                {
                    int at = (take * piles.Length) + pile;
                    if (!fits[at] || (round == 0 && piles[pile].IsWorn))
                    {
                        continue;
                    }
                    int some = Math.Min(missing, left[pile]);
                    given[at] += some;
                    left[pile] -= some;
                    missing -= some;
                }
            }
            while (missing > 0 && Exchange(take, missing, fits, given, left) is > 0 and int more)
            {
                missing -= more;
            }
            shortBy[take] = missing;
            isEnough &= missing == 0;
        }
        if (!isEnough)
        {
            return saysWhy ? Explain(takes, shortBy) : NotEnough;
        }
        for (int pile = 0; pile < piles.Length; pile++)
        {
            if (left[pile] < piles[pile].Count)
            {
                plan.Add(new(piles[pile].Item, piles[pile].Holder, piles[pile].Count - left[pile]));
            }
        }
        return null;
    }

    /// <summary>How many a take could get at most, whatever its own <see cref="ItemTake.Count"/> is.</summary>
    [NoAllocation]
    public static int Count(WorldView world, in ItemTake take, EntityId by)
    {
        using RentedList<ItemTake> takes = new();
        using RentedList<Pile> piles = new();
        takes.List.Add(take);
        FindPiles(world, takes.List, by, moves: null, piles.List);
        int count = 0;
        foreach (Pile pile in piles.List)
        {
            count += Fits(world, take, pile) ? pile.Count : 0;
        }
        return count;
    }

    // Finds the shortest chain in which each take gives up items to the one before it and gets others, up to a pile that has some left.
    private static int Exchange(int first, int missing, ReadOnlySpan<bool> fits, Span<int> given, Span<int> left)
    {
        int count = left.Length;
        using RentedList<int> giverList = new();
        using RentedList<int> takerList = new();
        using RentedList<int> waiting = new();
        // The pile through which each take is reached, and the take from which each pile is.
        Span<int> pileTo = Rent(giverList.List, count == 0 ? 0 : fits.Length / count);
        Span<int> takeTo = Rent(takerList.List, count);
        pileTo.Fill(None);
        takeTo.Fill(None);
        waiting.List.Add(first);
        for (int next = 0; next < waiting.List.Count; next++)
        {
            int take = waiting.List[next];
            for (int pile = 0; pile < count; pile++)
            {
                if (takeTo[pile] != None || !fits[(take * count) + pile])
                {
                    continue;
                }
                takeTo[pile] = take;
                if (left[pile] > 0)
                {
                    return Pass(first, pile, missing, pileTo, takeTo, given, left);
                }
                for (int other = 0; other < pileTo.Length; other++)
                {
                    if (other != first && pileTo[other] == None && given[(other * count) + pile] > 0)
                    {
                        pileTo[other] = pile;
                        waiting.List.Add(other);
                    }
                }
            }
        }
        return 0;
    }

    private static int Pass(int first, int last, int missing, ReadOnlySpan<int> pileTo, ReadOnlySpan<int> takeTo, Span<int> given, Span<int> left)
    {
        int count = left.Length;
        int some = Math.Min(missing, left[last]);
        for (int take = takeTo[last]; take != first; take = takeTo[pileTo[take]])
        {
            some = Math.Min(some, given[(take * count) + pileTo[take]]);
        }
        left[last] -= some;
        int pile = last;
        while (true)
        {
            int take = takeTo[pile];
            given[(take * count) + pile] += some;
            if (take == first)
            {
                return some;
            }
            pile = pileTo[take];
            given[(take * count) + pile] -= some;
        }
    }

    private static bool Fits(WorldView world, in ItemTake take, in Pile pile) =>
        take.From != default && (take.TakesWorn || !pile.IsWorn)
            && (pile.Owner == take.From || (world.TryGetGroup(pile.Owner, out EntityId group) && group == take.From && !world.IsAway(pile.Owner)))
            && world.GoesBy(pile.Item, take.What);

    // Whoever does it comes first, then the others of a group in their order, then whoever else is asked for.
    private static void FindPiles(WorldView world, IReadOnlyList<ItemTake> takes, EntityId by, IReadOnlyList<ItemMove>? moves, List<Pile> piles)
    {
        using RentedList<EntityId> owners = new();
        using RentedList<EntityId> members = new();
        for (int index = 0; index < takes.Count; index++)
        {
            EntityId from = takes[index].From;
            if (from == default || !world.IsGroup(from))
            {
                continue;
            }
            world.FindMembers(from, members.List);
            if (members.List.Contains(by))
            {
                AddOnce(owners.List, by);
            }
            foreach (EntityId member in members.List)
            {
                AddOnce(owners.List, member);
            }
        }
        for (int index = 0; index < takes.Count; index++)
        {
            if (takes[index].From != default && !world.IsGroup(takes[index].From))
            {
                AddOnce(owners.List, takes[index].From);
            }
        }
        foreach (EntityId owner in owners.List)
        {
            AddPilesOf(world, owner, by, moves, piles);
        }
    }

    // Opened piles first, then the smallest, which frees places, and among equals the one that was created first.
    private static void AddPilesOf(WorldView world, EntityId owner, EntityId by, IReadOnlyList<ItemMove>? moves, List<Pile> piles)
    {
        using RentedList<EntityId> holders = new();
        using RentedList<EntityId> held = new();
        int start = piles.Count;
        holders.List.Add(owner);
        for (int next = 0; next < holders.List.Count; next++)
        {
            EntityId holder = holders.List[next];
            world.FindHeld(holder, held.List);
            foreach (EntityId item in held.List)
            {
                holders.List.Add(item);
                if (world.HoldsSomething(item) || Moves(moves, item) || !world.CanTake(item, by))
                {
                    continue;
                }
                Pile pile = new(item, holder, owner, !world.GetSlots(item).IsEmpty, world.GetCount(item), IsOpened(world, item));
                int at = piles.Count;
                while (at > start && IsBefore(pile, piles[at - 1]))
                {
                    at--;
                }
                piles.Insert(at, pile);
            }
        }
    }

    private static bool IsBefore(in Pile pile, in Pile other) =>
        pile.IsOpened != other.IsOpened ? pile.IsOpened
            : pile.Count != other.Count ? pile.Count < other.Count : pile.Item.Serial < other.Item.Serial;

    private static bool IsOpened(WorldView world, EntityId item) => world.GetLeft(item) < world.GetCount(item) * world.GetCapacity(item);

    private static bool Moves(IReadOnlyList<ItemMove>? moves, EntityId item)
    {
        for (int index = 0; index < moves?.Count; index++)
        {
            if (moves[index].Item == item || moves[index].To == item)
            {
                return true;
            }
        }
        return false;
    }

    private static void AddOnce(List<EntityId> entities, EntityId entity)
    {
        if (!entities.Contains(entity))
        {
            entities.Add(entity);
        }
    }

    // Lists that are kept grow only until they are large enough.
    [IgnoreAllocation]
    private static Span<T> Rent<T>(List<T> list, int count)
    {
        CollectionsMarshal.SetCount(list, count);
        Span<T> all = CollectionsMarshal.AsSpan(list);
        all.Clear();
        return all;
    }

    // Made only when somebody is told why.
    [IgnoreAllocation]
    private static Refusal Explain(IReadOnlyList<ItemTake> takes, ReadOnlySpan<int> shortBy)
    {
        List<ItemTake> missing = [];
        for (int index = 0; index < takes.Count; index++)
        {
            if (shortBy[index] > 0)
            {
                missing.Add(takes[index] with { Count = shortBy[index] });
            }
        }
        return new("there are not enough items: {Subject} missing")
        {
            Kind = ItemRefusals.NotEnoughItems,
            Subject = new MissingItems(missing),
            Number = missing[0].Count,
            Of = missing[0].What,
        };
    }
}
