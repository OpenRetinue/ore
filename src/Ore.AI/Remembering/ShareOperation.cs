// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

/// <summary>A member of a group has noticed somebody, or has looked.</summary>
/// <param name="Use">The use of <see cref="SharedAwareness"/> that keeps the memory.</param>
/// <param name="Member">Who noticed them.</param>
/// <param name="Range">How near others have to be to hear of it.</param>
internal readonly record struct ShareSightings(EntityId Use, EntityId Member, float Range)
{
    /// <summary>Who was noticed, or the default for all whom the member has in sight.</summary>
    public EntityId Other { get; init; }

    /// <summary>Where they were noticed.</summary>
    public NavigationPlace Place { get; init; }

    /// <summary>The list of the member, for a look.</summary>
    public EntityId Table { get; init; }
}

/// <summary>The memory of a group has changed.</summary>
/// <param name="Use">The use that keeps it.</param>
internal readonly record struct GroupMemoryChanged(EntityId Use);

/// <summary>What came of it.</summary>
/// <param name="IsNew">Whether it can reach members whom no sighting of the one reached before, or who have forgotten them since.</param>
/// <param name="From">The sighting that it was written to, by its <see cref="GroupSighting.From"/>.</param>
/// <param name="Before">That sighting before, or null if it is new.</param>
internal readonly record struct SharedSightings(bool IsNew, Vector3 From, GroupSighting? Before);

/// <summary>Writes whom a member of a group has noticed to the memory of the group. It lands on the memory as it is then, so of several who notice somebody in one step only the
/// first has news.</summary>
internal sealed class ShareOperation(AwarenessOptions options, GroupMemory memory, ListKind<GroupSighting> sightings, ListKind<KnownRow> rows)
    : Operation<ShareSightings, SharedSightings>
{
    // Enough for a group that stands in several parts. With more, the nearest sighting is widened.
    private const int MostForOne = 4;

    // Up to this share of the range members count as standing at the same place, and others may hear them from that much farther away.
    private const float ShareForOnePlace = 0.25f;

    private readonly AwarenessOptions _options = options;
    private readonly GroupMemory _memory = memory;
    private readonly ListKind<GroupSighting> _sightings = sightings;
    private readonly ListKind<KnownRow> _rows = rows;

    protected override void Describe(in ShareSightings request, OperationScope scope)
    {
        scope.AddTarget(request.Use);
        scope.AddTarget(request.Member);
        scope.AllowChange(request.Use, _sightings);
    }

    protected override Refusal? Check(in ShareSightings request, WorldView world) => world.TryGetPlace(request.Member, out _) ? null : Refusal.Gone;

    protected override SharedSightings Resolve(in ShareSightings request, OperationRolls rolls)
    {
        if (request.Other == default)
        {
            return default;
        }
        WorldView world = rolls.World;
        using RentedList<GroupSighting> memory = new();
        world.GetList(request.Use, _sightings, memory.List);
        // An error is reported as the change lands, which asks again.
        _memory.Find(world, request.Use, request.Other, FindOldestTick(world, request, memory.List, out _), memory.List);
        Vector3 from = world.GetPlace(request.Member).Position;
        int index = FindPlace(memory.List, new WeakId(request.Other), from, request.Range, 0, out _);
        if (index < 0)
        {
            return new(true, from, null);
        }
        GroupSighting before = memory.List[index];
        return new(SpreadWith(before, from, request.Range) > before.Spread || before.Tick < world.Tick - world.TicksPerSecond, before.From, before);
    }

    protected override bool CanBeReplaced(in SharedSightings outcome) => false;

    protected override void Apply(in ShareSightings request, in SharedSightings outcome, OperationChanges changes)
    {
        WorldView world = changes.World;
        using RentedList<GroupSighting> memory = new();
        world.GetList(request.Use, _sightings, memory.List);
        DropOld(world, memory.List, FindOldestTick(world, request, memory.List, out Exception? error));
        if (error is not null)
        {
            changes.ReportFailure(request.Use, GroupMemory.MemoryQuestion, request.Member, error);
        }
        Vector3 from = world.GetPlace(request.Member).Position;
        int next = 0;
        if (request.Other != default)
        {
            Write(memory.List, new(new WeakId(request.Other), from, 0, request.Place, world.Tick), request.Range, ref next);
        }
        else
        {
            using RentedList<KnownRow> rows = new();
            world.GetList(request.Table, _rows, rows.List);
            foreach (KnownRow row in rows.List)
            {
                // Whom the member has just caught sight of they tell by themselves, or it would not be news any more.
                if (row.IsSeen && !row.IsJustSeen)
                {
                    Write(memory.List, new(row.Other, from, 0, row.Place, world.Tick), request.Range, ref next);
                }
            }
        }
        DropMost(memory.List);
        changes.SetList(request.Use, _sightings, CollectionsMarshal.AsSpan(memory.List));
    }

    protected override void Tell(in ShareSightings request, in SharedSightings outcome, OperationEvents events) => events.Tell(request.Use, new GroupMemoryChanged(request.Use));

    // Since when some member would still remember one of the sightings. The others are asked only about what the one who tells has forgotten.
    private long FindOldestTick(WorldView world, in ShareSightings request, List<GroupSighting> memory, out Exception? error)
    {
        long since = _memory.OldestTick(world, request.Member, out error);
        long oldest = long.MaxValue;
        foreach (GroupSighting one in memory)
        {
            oldest = Math.Min(oldest, one.Tick);
        }
        if (oldest >= since)
        {
            return since;
        }
        using RentedList<EntityId> members = new();
        world.FindMembers(world.GetOwner(request.Use), members.List);
        for (int index = 0; index < members.List.Count && oldest < since; index++)
        {
            // Whoever's memory fails reports it as they look.
            since = Math.Min(since, _memory.OldestTick(world, members.List[index], out _));
        }
        return since;
    }

    private void DropOld(WorldView world, List<GroupSighting> memory, long since)
    {
        int kept = 0;
        WeakId asked = default;
        bool isThere = false;
        for (int index = 0; index < memory.Count; index++)
        {
            GroupSighting one = memory[index];
            if (one.Tick < since)
            {
                continue;
            }
            // Those about the same other stand together.
            if (one.Other != asked)
            {
                asked = one.Other;
                isThere = world.TryResolve(asked, out EntityId other) && RememberOperation.IsThere(world, other, _options.Life);
            }
            if (isThere)
            {
                memory[kept++] = one;
            }
        }
        memory.RemoveRange(kept, memory.Count - kept);
    }

    // A member knows most others in the order in which the group does, so the search for one begins behind the one before.
    private static void Write(List<GroupSighting> memory, in GroupSighting added, float range, ref int next)
    {
        int index = FindPlace(memory, added.Other, added.From, range, next, out next);
        if (index < 0)
        {
            memory.Insert(next++, added);
            return;
        }
        GroupSighting present = memory[index];
        memory[index] = added with { From = present.From, Spread = SpreadWith(present, added.From, range) };
    }

    // The place stays where the first one stood. If it moved to whoever looked last, those near only one of them would hear by turns.
    private static float SpreadWith(in GroupSighting present, Vector3 from, float range) =>
        float.IsPositiveInfinity(range) ? 0 : Math.Max(present.Spread, Vector3.Distance(present.From, from));

    // The sighting that is about the same place, or -1 for a new one, which goes to the end of those about the same other.
    private static int FindPlace(List<GroupSighting> memory, WeakId other, Vector3 from, float range, int start, out int end)
    {
        int first = FindFirst(memory, other, start);
        int nearest = first;
        for (end = first; end < memory.Count && memory[end].Other == other; end++)
        {
            nearest = Vector3.DistanceSquared(memory[end].From, from) < Vector3.DistanceSquared(memory[nearest].From, from) ? end : nearest;
        }
        return end > first && (end - first == MostForOne || Vector3.Distance(memory[nearest].From, from) <= range * ShareForOnePlace) ? nearest : -1;
    }

    // The start is between two others, so that none is found in the middle of its sightings.
    private static int FindFirst(List<GroupSighting> memory, WeakId other, int start)
    {
        for (int index = start; index < memory.Count; index++)
        {
            if (memory[index].Other == other)
            {
                return index;
            }
        }
        for (int index = 0; index < start; index++)
        {
            if (memory[index].Other == other)
            {
                return index;
            }
        }
        return memory.Count;
    }

    // A group knows of as many as one actor, and forgets those first of whom it has heard nothing for the longest time.
    private void DropMost(List<GroupSighting> memory)
    {
        while (CountOthers(memory) > _options.MostKnown)
        {
            int stalest = 0;
            long stalestTick = long.MaxValue;
            for (int first = 0, end; first < memory.Count; first = end)
            {
                long last = memory[first].Tick;
                for (end = first + 1; end < memory.Count && memory[end].Other == memory[first].Other; end++)
                {
                    last = Math.Max(last, memory[end].Tick);
                }
                (stalest, stalestTick) = last < stalestTick ? (first, last) : (stalest, stalestTick);
            }
            WeakId dropped = memory[stalest].Other;
            int count = 1;
            while (stalest + count < memory.Count && memory[stalest + count].Other == dropped)
            {
                count++;
            }
            memory.RemoveRange(stalest, count);
        }
    }

    private static int CountOthers(List<GroupSighting> memory)
    {
        int count = 0;
        for (int index = 0; index < memory.Count; index++)
        {
            count += index == 0 || memory[index].Other != memory[index - 1].Other ? 1 : 0;
        }
        return count;
    }
}
