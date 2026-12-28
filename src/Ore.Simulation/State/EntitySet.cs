// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>
/// A compact set of entities. It can change while it is listed: a pass covers the entities that were in the set when it
/// began and skips those removed since. One that is removed and added again counts as new, and is not visited.
/// </summary>
/// <remarks>A removal during a pass leaves a gap, so that nothing moves under the pass. The gaps are closed when the
/// last pass ends.</remarks>
internal class EntitySet
{
    // Smaller ones are no large copy, and many of them never fill up.
    private const int LeastToGrowAhead = 512;

    private readonly List<int> _gaps = [];

    // By slot, the place plus 1 of the entity that had it last, which may be gone.
    private readonly PagedArray<int> _placeOf = new();
    private EntityId[] _entities = [];
    private int _end;
    private int _passes;

    // How many entities let it grow ahead.
    private int _soonFull = int.MaxValue;

    /// <summary>What is told when the set is soon full, if anybody lets it grow ahead.</summary>
    public SetGrowth? Growth { private get; set; }

    public int Count => _end - _gaps.Count;

    /// <summary>How often an entity was added or removed, or given a value, since the set was made.</summary>
    public long Changes { get; protected set; }

    /// <summary>Every place, in which a gap holds the default identifier. The span holds until the next change.</summary>
    public ReadOnlySpan<EntityId> Places => _entities.AsSpan(0, _end);

    public bool Contains(EntityId entity) => IndexOf(entity) >= 0;

    /// <summary>Adds an entity, and returns false when it is there already.</summary>
    public bool Add(EntityId entity)
    {
        if (Contains(entity))
        {
            return false;
        }
        if (_end == _entities.Length)
        {
            int capacity = Math.Max(16, _end * 2);
            Array.Resize(ref _entities, capacity);
            // Room for a gap at every place, so that the removal of many at once in a pass never grows the list.
            _gaps.EnsureCapacity(capacity);
            TryResizeValues(capacity);
            FindSoonFull();
        }
        Place(entity, _end++);
        Changes++;
        if (_end >= _soonFull && Growth is { } growth)
        {
            growth.IsDue = true;
        }
        return true;
    }

    /// <summary>Makes one array larger if the set is soon full, and returns false when nothing was to be done. Called once a step, it spreads what <see cref="Add"/> would
    /// otherwise copy at once.</summary>
    public bool GrowAhead()
    {
        if (_end < _soonFull)
        {
            return false;
        }
        int capacity = _entities.Length * 2;
        if (TryResizeValues(capacity))
        {
            return true;
        }
        if (_gaps.Capacity < capacity)
        {
            _gaps.EnsureCapacity(capacity);
            return true;
        }
        // The last, since their number says how many have room.
        Array.Resize(ref _entities, capacity);
        FindSoonFull();
        return true;
    }

    private void FindSoonFull() => _soonFull = _entities.Length < LeastToGrowAhead ? int.MaxValue : _entities.Length * 3 / 4;

    public bool Remove(EntityId entity)
    {
        int index = IndexOf(entity);
        if (index < 0)
        {
            return false;
        }
        Changes++;
        Empty(index);
        if (_passes > 0)
        {
            _gaps.Add(index);
        }
        else
        {
            Close(index);
        }
        return true;
    }

    public Pass GetEnumerator() => new(this);

    /// <summary>The place of an entity, or -1. It holds until the next change.</summary>
    protected int IndexOf(EntityId entity)
    {
        // A gap holds the default identifier, which would otherwise be found there.
        if (entity == default)
        {
            return -1;
        }
        int index = _placeOf.Get(entity.Slot) - 1;
        return index >= 0 && _entities[index] == entity ? index : -1;
    }

    /// <summary>Makes room for as many values, and returns false when there is.</summary>
    protected virtual bool TryResizeValues(int capacity) => false;

    protected virtual void MoveValue(int from, int to)
    {
    }

    protected virtual void ClearValue(int index)
    {
    }

    private void Place(EntityId entity, int index)
    {
        _entities[index] = entity;
        _placeOf.At(entity.Slot) = index + 1;
    }

    private void Empty(int index)
    {
        _entities[index] = default;
        ClearValue(index);
    }

    // Moves the last entity into the gap. The end can have gaps of its own, which are dropped first.
    private void Close(int gap)
    {
        while (_end > 0 && _entities[_end - 1] == default)
        {
            _end--;
        }
        if (gap >= _end)
        {
            return;
        }
        int last = --_end;
        MoveValue(last, gap);
        Place(_entities[last], gap);
        Empty(last);
    }

    private void EndPass()
    {
        if (--_passes > 0)
        {
            return;
        }
        foreach (int gap in _gaps)
        {
            Close(gap);
        }
        _gaps.Clear();
    }

    /// <summary>One listing of the set. It has to be disposed, as <c>foreach</c> does.</summary>
    public ref struct Pass
    {
        private readonly EntitySet _set;
        private readonly int _end;
        private int _next;

        internal Pass(EntitySet set)
        {
            _set = set;
            _end = set._end;
            set._passes++;
        }

        public EntityId Current { get; private set; }

        public bool MoveNext()
        {
            while (_next < _end)
            {
                Current = _set._entities[_next++];
                if (Current != default)
                {
                    return true;
                }
            }
            return false;
        }

        public readonly void Dispose() => _set.EndPass();
    }
}

/// <summary>Whether any of the sets that share it is soon full.</summary>
internal sealed class SetGrowth
{
    public bool IsDue { get; set; }
}
