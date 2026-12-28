// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Lets rules watch entities that they are not attached to.</content>
internal sealed partial class RuleRunner
{
    // The watches of one entity while they are told. No event is told during the call of a rule, so one list is enough.
    private readonly List<Watching> _watches = [];

    // For each watched entity, its watches that answer a kind of call, in their order. Made when first asked for and dropped
    // when a watch is added; a watch that ended stays in it until enough of them have.
    private readonly Dictionary<(EntityId Watched, Type Kind), List<Watching>> _watchesOf = [];
    private readonly Dictionary<EntityId, List<Type>> _kindsWatched = [];

    // By the power of two that is their capacity, so that a long one does not go to a few watches while a short one grows.
    private readonly Stack<List<Watching>>[] _freeWatching = [.. Enumerable.Range(0, 31).Select(static _ => new Stack<List<Watching>>())];

    // For whatever none of the watches of an entity answers. Nothing is ever added to it.
    private readonly List<Watching> _noWatches = [];
    private readonly Stack<List<Type>> _freeKinds = new();
    private int _sweepAt = 64;

    // Counts watches and claims, so that their order outlasts new identifiers.
    private long _nextOrder;

    public bool Watch(EntityId use, EntityId entity)
    {
        ThrowIfLastCall("a watch");
        ThrowIfTooLate(use, "a watch", ~SleepReasons.None);
        if (!Exists(entity))
        {
            return false;
        }
        if (FindWatch(use, entity) == default)
        {
            EntityId watch = Store.Create();
            Store.Link(watch, _schema.WatchOf, use);
            Store.Link(watch, _schema.Watched, entity);
            Store.Set(watch, _schema.Order, _nextOrder++);
            ForgetWatches(entity);
        }
        return true;
    }

    public bool StopWatching(EntityId use, EntityId entity)
    {
        EntityId watch = FindWatch(use, entity);
        return watch != default && Store.Remove(watch);
    }

    private EntityId FindWatch(EntityId use, EntityId entity)
    {
        if (Store.Exists(entity))
        {
            foreach (EntityId watch in Store.Sources(entity, _schema.Watched))
            {
                if (WatcherOf(watch) == use)
                {
                    return watch;
                }
            }
        }
        return default;
    }

    private EntityId WatcherOf(EntityId watch)
    {
        Store.TryGetTarget(watch, _schema.WatchOf, out EntityId use);
        return use;
    }

    internal void TellWatchersInRoles<TEvent>(EntityId target, in TEvent happened, long until)
        where TEvent : struct
    {
        TellWatchers(Landing.Source, new WatchedRoleCall<TEvent, AsSource>(Landing.Source, happened), until);
        TellWatchers(Landing.Means, new WatchedRoleCall<TEvent, AsMeans>(Landing.Means, happened), until);
        foreach (EntityId place in Landing.Places)
        {
            TellWatchers(place, new WatchedRoleCall<TEvent, AsPlace>(place, happened), until);
        }
        foreach ((EntityId who, EntityId group) in Landing.Members)
        {
            if (target == default || who == target)
            {
                TellWatchers(group, new WatchedRoleCall<TEvent, AsMember>(group, happened, new(who)), until);
            }
        }
        TellWatchers(_world, new WatchedRoleCall<TEvent, AsPlace>(_world, happened), until);
    }

    // Those that began in reaction to the event itself, from the given number on, do not hear it.
    internal void TellWatchers<TCall>(EntityId watched, TCall call, long until)
        where TCall : struct, IRuleCall
    {
        if (!CanBeHeard<TCall>() || !Store.Exists(watched))
        {
            return;
        }
        // Most entities are watched by nobody, and nothing is kept for them.
        if (Store.Sources(watched, _schema.Watched).Count == 0)
        {
            ForgetWatches(watched);
            return;
        }
        List<Watching> watching = WatchesOf(watched, TCall.Kind ?? typeof(IRuleCall));
        int ended = 0;
        foreach (Watching one in watching)
        {
            if (one.Order >= until)
            {
                break;
            }
            if (Store.Exists(one.Watch))
            {
                _watches.Add(one);
            }
            else
            {
                ended++;
            }
        }
        if (ended * 2 > watching.Count)
        {
            ForgetWatches(watched);
        }
        foreach (Watching one in _watches)
        {
            // An earlier one may have stopped it.
            if (Store.Exists(one.Watch))
            {
                CallAndPassOn(one.Use, call);
            }
        }
        _watches.Clear();
    }

    // A watcher that does not answer the kind of call is left out, as a cast would leave it out.
    private List<Watching> WatchesOf(EntityId watched, Type kind)
    {
        if (_watchesOf.TryGetValue((watched, kind), out List<Watching>? found))
        {
            return found;
        }
        if (_watchesOf.Count >= _sweepAt)
        {
            SweepWatches();
        }
        bool all = kind == typeof(IRuleCall);
        foreach (EntityId watch in Store.Sources(watched, _schema.Watched))
        {
            EntityId use = WatcherOf(watch);
            if (all || (Store.TryGet(use, _schema.Rule, out AttachedRule watcher) && Kinds.Answers(watcher.Declaration.Rule, kind)))
            {
                _watches.Add(new Watching(Store.Get(watch, _schema.Order), watch, use));
            }
        }
        _watches.Sort(static (left, right) => left.Order.CompareTo(right.Order));
        found = TakeWatching(_watches.Count);
        if (_watches.Count > 0)
        {
            found.AddRange(_watches);
            _watches.Clear();
        }
        _watchesOf.Add((watched, kind), found);
        if (!_kindsWatched.TryGetValue(watched, out List<Type>? kinds))
        {
            kinds = _freeKinds.TryPop(out List<Type>? freeKinds) ? freeKinds : [];
            _kindsWatched.Add(watched, kinds);
        }
        kinds.Add(kind);
        return found;
    }

    private List<Watching> TakeWatching(int count)
    {
        if (count == 0)
        {
            return _noWatches;
        }
        int capacity = (int)BitOperations.RoundUpToPowerOf2((uint)count);
        return _freeWatching[BitOperations.Log2((uint)capacity)].TryPop(out List<Watching>? free) ? free : new(capacity);
    }

    private void ForgetWatches(EntityId watched)
    {
        if (!_kindsWatched.Remove(watched, out List<Type>? kinds))
        {
            return;
        }
        foreach (Type kind in kinds)
        {
            _watchesOf.Remove((watched, kind), out List<Watching>? watching);
            if (watching != _noWatches)
            {
                watching!.Clear();
                _freeWatching[BitOperations.Log2((uint)watching.Capacity)].Push(watching);
            }
        }
        kinds.Clear();
        _freeKinds.Push(kinds);
    }

    // Drops what is kept for entities that are gone, once there is twice as much as after the last time.
    private void SweepWatches()
    {
        foreach (EntityId watched in _kindsWatched.Keys)
        {
            if (!Store.Exists(watched))
            {
                ForgetWatches(watched);
            }
        }
        _sweepAt = Math.Max(64, _watchesOf.Count * 2);
    }

    private readonly record struct Watching(long Order, EntityId Watch, EntityId Use);
}
