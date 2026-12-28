// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>Who has harmed whom in the last seconds, so that nobody falls asleep in a fight with somebody awake. It is in the save, written where it changes, since there can be many.</summary>
/// <param name="world">The world.</param>
/// <param name="kind">The list in which each has theirs.</param>
/// <param name="seconds">How long a fight counts after the last harm.</param>
internal sealed class RecentFights(World world, ListKind<SavedFight> kind, double seconds)
{
    private readonly World _world = world;
    private readonly ListKind<SavedFight> _kind = kind;
    private readonly double _seconds = seconds;
    private readonly Dictionary<EntityId, Dictionary<EntityId, double>> _fights = [];

    // They live for seconds, so what one had is kept for the next.
    private readonly Stack<Dictionary<EntityId, double>> _free = [];
    private readonly List<EntityId> _ended = [];
    private readonly List<SavedFight> _kept = [];

    /// <summary>Whether somebody has fought in the last seconds with somebody who is awake.</summary>
    public bool HasAnyWithSomebodyAwake(WorldView view, EntityId who, double now)
    {
        if (_fights.TryGetValue(who, out Dictionary<EntityId, double>? others))
        {
            foreach ((EntityId other, double at) in others)
            {
                if (now - at <= _seconds && WorldRegions.IsAwake(view, other))
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>One of two has harmed the other.</summary>
    public void Note(EntityId target, EntityId source, double at)
    {
        Add(target, source, at);
        Add(source, target, at);
        Keep(target);
        Keep(source);
    }

    /// <summary>Forgets the fights of somebody who goes.</summary>
    public void End(EntityId who)
    {
        if (_fights.Remove(who, out Dictionary<EntityId, double>? others))
        {
            others.Clear();
            _free.Push(others);
            if (_world.Store.Exists(who))
            {
                WorldRegions.SetList(_world.Store, who, _kind, ReadOnlySpan<SavedFight>.Empty);
            }
        }
    }

    /// <summary>Forgets the fights that are too long ago to count.</summary>
    public void DropOld(double now)
    {
        foreach ((EntityId who, Dictionary<EntityId, double> others) in _fights)
        {
            int before = others.Count;
            foreach ((EntityId other, double at) in others)
            {
                if (now - at > _seconds)
                {
                    others.Remove(other);
                }
            }
            if (others.Count == 0)
            {
                _ended.Add(who);
            }
            else if (others.Count < before)
            {
                Keep(who);
            }
        }
        foreach (EntityId who in _ended)
        {
            End(who);
        }
        _ended.Clear();
    }

    /// <summary>Takes up what the save says.</summary>
    public void Restore()
    {
        foreach (EntityId who in _world.Store.With(_kind))
        {
            foreach (ListEntry<SavedFight> fight in _world.Store.Entries(who, _kind))
            {
                Add(who, fight.Value.Other.Target, fight.Value.At);
            }
        }
    }

    private void Add(EntityId one, EntityId other, double at)
    {
        if (!_fights.TryGetValue(one, out Dictionary<EntityId, double>? others))
        {
            _fights.Add(one, others = _free.TryPop(out Dictionary<EntityId, double>? free) ? free : []);
        }
        others[other] = at;
    }

    private void Keep(EntityId who)
    {
        if (_world.View.Exists(who) && _fights.TryGetValue(who, out Dictionary<EntityId, double>? others))
        {
            _kept.Clear();
            foreach ((EntityId other, double at) in others)
            {
                _kept.Add(new SavedFight(new WeakId(other), at));
            }
            _kept.Sort(static (one, other) => one.Other.Target.Value.CompareTo(other.Other.Target.Value));
            WorldRegions.SetList(_world.Store, who, _kind, CollectionsMarshal.AsSpan(_kept));
        }
    }
}
