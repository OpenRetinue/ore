// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

/// <summary>Reads whom the members of a group with <see cref="SharedAwareness"/> have noticed. The use of that rule keeps the list.</summary>
internal sealed class GroupMemory(AwarenessOptions options, ListKind<GroupSighting> sightings)
{
    internal const string MemoryQuestion = "How long an observer remembers others";

    // More than any world lasts, and little enough to add to a tick.
    private const double MostTicks = long.MaxValue / 2;

    internal static readonly StackId Stack = new("ai:shared-awareness");

    private static readonly ListMatch<GroupSighting, Wanted> Covers = static (in GroupSighting one, in Wanted wanted) =>
        one.Other == wanted.Other && one.Tick >= wanted.Since && (float.IsPositiveInfinity(wanted.Range) || Vector3.Distance(one.From, wanted.At) <= one.Spread);

    private readonly AwarenessOptions _options = options;
    private readonly ListKind<GroupSighting> _sightings = sightings;

    /// <summary>Finds the use through which somebody shares with their group, if there is one that is awake.</summary>
    public static bool TryFind(WorldView world, EntityId who, out EntityId use, [NotNullWhen(true)] out SharedAwareness? shared)
    {
        (use, shared) = (default, null);
        return world.TryGetGroup(who, out EntityId group) && world.TryFindRule(group, out use, out shared) && world.IsAwake(use);
    }

    /// <summary>Whether all whom a member at a place can tell of another learn of them anyway, from what was noticed since a tick.</summary>
    public bool Knows(WorldView world, EntityId use, float range, Vector3 at, EntityId other, long since) =>
        world.TryFindInList(use, _sightings, new Wanted(new WeakId(other), at, range, since), Covers, out _);

    /// <summary>Finds the sightings of one other since a tick.</summary>
    public void Find(WorldView world, EntityId use, EntityId other, long since, List<GroupSighting> found)
    {
        world.GetList(use, _sightings, found);
        int kept = 0;
        for (int index = 0; index < found.Count; index++)
        {
            if (found[index].Other == new WeakId(other) && found[index].Tick >= since)
            {
                found[kept++] = found[index];
            }
        }
        found.RemoveRange(kept, found.Count - kept);
    }

    /// <summary>Whether somebody could learn of one of the sightings already before one was added, widened or renewed, and would still remember it.</summary>
    public bool Reach(WorldView world, List<GroupSighting> sightings, float range, EntityId reader, in SharedSightings change, out Exception? error)
    {
        // Where there is no range, a member may have no place.
        world.TryGetPlace(reader, out NavigationPlace at);
        world.TryGetBody(reader, out CylinderShape body);
        long since = OldestTick(world, reader, out error);
        foreach (GroupSighting one in sightings)
        {
            GroupSighting? before = one.From == change.From ? change.Before : one;
            if (before is { } known && known.Tick >= since && Vector3.Distance(known.From, at.Position) - body.Radius <= range + known.Spread)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Finds what somebody can learn from it: for each other the latest sighting that is near enough and that they would still remember.</summary>
    public void Read(WorldView world, EntityId use, EntityId reader, float range, List<GroupSighting> found, out Exception? error)
    {
        found.Clear();
        long since = OldestTick(world, reader, out error);
        Vector3 at = world.GetPlace(reader).Position;
        world.TryGetBody(reader, out CylinderShape body);
        world.GetList(use, _sightings, found);
        int kept = 0;
        for (int index = 0; index < found.Count; index++)
        {
            GroupSighting one = found[index];
            if (one.Tick < since || Vector3.Distance(one.From, at) - body.Radius > range + one.Spread)
            {
                continue;
            }
            if (kept > 0 && found[kept - 1].Other == one.Other)
            {
                found[kept - 1] = one.Tick > found[kept - 1].Tick ? one : found[kept - 1];
            }
            else
            {
                found[kept++] = one;
            }
        }
        found.RemoveRange(kept, found.Count - kept);
    }

    /// <summary>Since when somebody would still remember what a friend told them.</summary>
    public long OldestTick(WorldView world, EntityId observer, out Exception? error)
    {
        float seconds = MemorySecondsOf(world, observer, NoticedBy.Friend, out error);
        return float.IsPositiveInfinity(seconds) ? long.MinValue : world.Tick - Math.Max(1, (long)Math.Round(seconds * world.TicksPerSecond)) + 1;
    }

    /// <summary>For how many seconds an observer remembers others, or infinity, also for more than can be counted. If the game fails to say it, it is as long as
    /// without <see cref="AwarenessOptions.GetMemorySeconds"/>, and the caller reports the error.</summary>
    public float MemorySecondsOf(WorldView world, EntityId observer, DefinitionId how, out Exception? error)
    {
        error = null;
        try
        {
            float seconds = _options.GetMemorySeconds(world, observer, how);
            return float.IsNaN(seconds) ? throw new InvalidOperationException("NaN is no time to remember somebody.")
                : seconds * (double)world.TicksPerSecond < MostTicks ? seconds : float.PositiveInfinity;
        }
        catch (Exception thrown)
        {
            error = thrown;
            return AwarenessOptions.DefaultMemorySeconds;
        }
    }

    private readonly record struct Wanted(WeakId Other, Vector3 At, float Range, long Since);
}
