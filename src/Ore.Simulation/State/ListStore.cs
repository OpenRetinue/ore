// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>
/// The lists of one kind. An entity whose list is empty is not in the set. A list can change while it is listed: a pass
/// covers the entries that were there when it began, in their order, and skips those removed since.
/// </summary>
internal sealed class ListStore<T>(ListKind<T> kind) : IStateStore
    where T : struct
{
    private const string SavedName = "lists";
    private const string LastKeyName = "lastKey";

    private readonly StateSet<ListBlock> _blocks = new();
    private readonly ListPool<T> _pool = new();
    private readonly PassBuffers<ulong> _passKeys = new();
    private readonly DueTimes<T>? _due = kind.Form.CreateDueTimes();
    private ulong _lastKey;

    public EntitySet Entities => _blocks;

    public int CountOf(EntityId entity) => _blocks.TryGet(entity, out ListBlock block) ? block.Count : 0;

    public bool TryGet(EntityId entity, ulong key, out T value)
    {
        Span<ListEntry<T>> entries = EntriesOf(entity);
        int index = IndexOf(entries, key);
        value = index < 0 ? default : entries[index].Value;
        return index >= 0;
    }

    /// <summary>Finds the first value that matches, without a copy of the list.</summary>
    public bool TryFind<TWanted>(EntityId entity, in TWanted wanted, ListMatch<T, TWanted> matches, out T value)
    {
        foreach (ref readonly ListEntry<T> entry in EntriesOf(entity))
        {
            if (matches(entry.Value, wanted))
            {
                value = entry.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    /// <summary>Changes the first value that matches, which keeps its key and place. Returns false when there is none.</summary>
    public bool ReplaceFirst<TWanted>(EntityId entity, in TWanted wanted, ListMatch<T, TWanted> matches, in T value) =>
        TryFindKey(entity, wanted, matches, out ulong key) && Replace(entity, key, value);

    /// <summary>Removes the first value that matches, and returns false when there is none.</summary>
    public bool RemoveFirst<TWanted>(EntityId entity, in TWanted wanted, ListMatch<T, TWanted> matches) =>
        TryFindKey(entity, wanted, matches, out ulong key) && Remove(entity, key);

    private bool TryFindKey<TWanted>(EntityId entity, in TWanted wanted, ListMatch<T, TWanted> matches, out ulong key)
    {
        foreach (ref readonly ListEntry<T> entry in EntriesOf(entity))
        {
            if (matches(entry.Value, wanted))
            {
                key = entry.Key;
                return true;
            }
        }
        key = 0;
        return false;
    }

    /// <summary>Adds the values of a list to another in their order. Nothing can change the list meanwhile, so it needs no pass.</summary>
    public void AddTo(EntityId entity, List<T> values)
    {
        Span<ListEntry<T>> entries = EntriesOf(entity);
        values.EnsureCapacity(values.Count + entries.Length);
        foreach (ref readonly ListEntry<T> entry in entries)
        {
            values.Add(entry.Value);
        }
    }

    /// <summary>Adds an entry at the end, and returns its key.</summary>
    public ulong Add(EntityId entity, in T value)
    {
        ListEntry<T> entry = NewEntry(entity, value);
        Grow(entity)[^1] = entry;
        return entry.Key;
    }

    /// <summary>Changes the value of an entry, which keeps its key and place. Returns false when it is gone.</summary>
    public bool Replace(EntityId entity, ulong key, in T value)
    {
        Span<ListEntry<T>> entries = EntriesOf(entity);
        int index = IndexOf(entries, key);
        if (index < 0)
        {
            return false;
        }
        _due?.Set(new DueEntry(entity, key), value);
        entries[index] = new ListEntry<T>(key, value);
        return true;
    }

    /// <summary>Replaces the whole list. Every entry is a new one with a new key.</summary>
    public void ReplaceAll(EntityId entity, ReadOnlySpan<T> values)
    {
        if (values.IsEmpty)
        {
            Remove(entity);
            return;
        }
        if (_blocks.TryGet(entity, out ListBlock old))
        {
            ClearDue(entity, old);
            _pool.Return(old);
        }
        ListBlock block = _pool.Rent(values.Length);
        _blocks.Set(entity, block);
        Span<ListEntry<T>> entries = _pool.EntriesOf(block);
        for (int index = 0; index < values.Length; index++)
        {
            entries[index] = NewEntry(entity, values[index]);
        }
    }

    /// <summary>Removes an entry, and returns false when it is gone already.</summary>
    public bool Remove(EntityId entity, ulong key)
    {
        Span<ListEntry<T>> entries = EntriesOf(entity);
        int index = IndexOf(entries, key);
        if (index < 0)
        {
            return false;
        }
        if (entries.Length == 1)
        {
            return Remove(entity);
        }
        _due?.Clear(new DueEntry(entity, key));
        entries[(index + 1)..].CopyTo(entries[index..]);
        entries[^1] = default;
        _blocks.TryGet(entity, out ListBlock block);
        _blocks.Set(entity, block with { Count = block.Count - 1 });
        return true;
    }

    /// <summary>Removes the whole list, and returns false when the entity has none.</summary>
    public bool Remove(EntityId entity)
    {
        if (!_blocks.TryGet(entity, out ListBlock block))
        {
            return false;
        }
        ClearDue(entity, block);
        _pool.Return(block);
        return _blocks.Remove(entity);
    }

    /// <inheritdoc cref="DueTimes{T}.TryTake"/>
    public bool TryTakeDue(long tick, out EntityId entity, out ulong key)
    {
        bool found = (_due ?? throw kind.HasNoDueTimes()).TryTake(tick, out DueEntry entry);
        (entity, key) = entry;
        return found;
    }

    public bool AreAlike(EntityId one, EntityId other)
    {
        Span<ListEntry<T>> entries = EntriesOf(one);
        Span<ListEntry<T>> others = EntriesOf(other);
        bool areAlike = entries.Length == others.Length;
        for (int index = 0; areAlike && index < entries.Length; index++)
        {
            areAlike = EqualityComparer<T>.Default.Equals(entries[index].Value, others[index].Value);
        }
        return areAlike;
    }

    public void Repeat(EntityId from, EntityId to)
    {
        T[] values = new T[CountOf(from)];
        Span<ListEntry<T>> entries = EntriesOf(from);
        for (int index = 0; index < values.Length; index++)
        {
            values[index] = entries[index].Value;
        }
        ReplaceAll(to, values);
    }

    public bool GrowAhead() => _due?.GrowAhead() ?? false;

    public IStateCopy CreateCopy() => new Copy(kind.Form);

    public void CopyTo(IStateCopy copy, ReadOnlySpan<EntityId> entities)
    {
        Copy target = (Copy)copy;
        target.LastKey = _lastKey;
        foreach (EntityId entity in entities)
        {
            if (!_blocks.TryGet(entity, out ListBlock block))
            {
                continue;
            }
            target.Lists.Add((entity, block.Count));
            foreach (ListEntry<T> entry in _pool.EntriesOf(block))
            {
                target.Entries.Add((entry, _due?.Contains(new DueEntry(entity, entry.Key))));
            }
        }
    }

    /// <summary>Adds saved lists.</summary>
    public void Read(StateReader reader)
    {
        _lastKey = reader.ReadNumber(LastKeyName);
        HashSet<ulong> keys = [];
        foreach (JsonElement list in reader.Rows(SavedName))
        {
            EntityId entity = reader.ReadNewOwner(list[0], _blocks);
            foreach (JsonElement row in list.EnumerateArray().Skip(1))
            {
                ulong key = ReadKey(row[0], keys);
                T value = kind.Form.Read(row[1]);
                Grow(entity)[^1] = new ListEntry<T>(key, value);
                _due?.Restore(new DueEntry(entity, key), value, row);
            }
        }
    }

    /// <summary>Begins a pass over the list of an entity.</summary>
    public Pass BeginPass(EntityId entity) => new(this, entity);

    // Looks at the expected place first, where a pass finds its entries unless the list changed.
    private static int IndexOf(ReadOnlySpan<ListEntry<T>> entries, ulong key, int expected = 0)
    {
        if (expected < entries.Length && entries[expected].Key == key)
        {
            return expected;
        }
        for (int index = 0; index < entries.Length; index++)
        {
            if (entries[index].Key == key)
            {
                return index;
            }
        }
        return -1;
    }

    private ulong ReadKey(JsonElement saved, HashSet<ulong> used)
    {
        ulong key = saved.GetUInt64();
        if (key == 0 || key > _lastKey)
        {
            throw new InvalidDataException($"The key {key} was never issued.");
        }
        return used.Add(key) ? key : throw new InvalidDataException($"The key {key} is used twice.");
    }

    private Span<ListEntry<T>> EntriesOf(EntityId entity) =>
        _blocks.TryGet(entity, out ListBlock block) ? _pool.EntriesOf(block) : default;

    private ListEntry<T> NewEntry(EntityId entity, in T value)
    {
        ListEntry<T> entry = new(++_lastKey, value);
        _due?.Set(new DueEntry(entity, entry.Key), value);
        return entry;
    }

    private void ClearDue(EntityId entity, ListBlock block)
    {
        if (_due is null)
        {
            return;
        }
        foreach (ListEntry<T> entry in _pool.EntriesOf(block))
        {
            _due.Clear(new DueEntry(entity, entry.Key));
        }
    }

    // Makes room for one more entry at the end of the list, which is created when the entity has none.
    private Span<ListEntry<T>> Grow(EntityId entity)
    {
        ListBlock block;
        if (!_blocks.TryGet(entity, out ListBlock old))
        {
            block = _pool.Rent(1);
        }
        else if (old.Count < old.Capacity)
        {
            block = old with { Count = old.Count + 1 };
        }
        else
        {
            block = _pool.Rent(old.Count + 1);
            _pool.EntriesOf(old).CopyTo(_pool.EntriesOf(block));
            _pool.Return(old);
        }
        _blocks.Set(entity, block);
        return _pool.EntriesOf(block);
    }

    /// <summary>One listing of a list. It has to be disposed, as <c>foreach</c> does.</summary>
    public ref struct Pass
    {
        private readonly ListStore<T> _store;
        private readonly EntityId _entity;
        private readonly ulong[] _keys;
        private readonly int _count;
        private int _next;

        internal Pass(ListStore<T> store, EntityId entity)
        {
            _store = store;
            _entity = entity;
            Span<ListEntry<T>> entries = store.EntriesOf(entity);
            _count = entries.Length;
            _keys = store._passKeys.Rent(_count);
            for (int index = 0; index < _count; index++)
            {
                _keys[index] = entries[index].Key;
            }
        }

        public ListEntry<T> Current { get; private set; }

        public bool MoveNext()
        {
            while (_next < _count)
            {
                Span<ListEntry<T>> entries = _store.EntriesOf(_entity);
                int index = IndexOf(entries, _keys[_next], expected: _next);
                _next++;
                if (index >= 0)
                {
                    Current = entries[index];
                    return true;
                }
            }
            return false;
        }

        public readonly void Dispose() => _store._passKeys.Return(_keys);
    }

    private sealed class Copy(ValueForm<T> form) : IStateCopy
    {
        public ulong LastKey { get; set; }

        public List<(EntityId Entity, int Count)> Lists { get; } = [];

        /// <summary>The entries of every list, one list after the other.</summary>
        public List<(ListEntry<T> Entry, bool? IsDue)> Entries { get; } = [];

        public void Clear()
        {
            Lists.Clear();
            Entries.Clear();
        }

        public void Write(Utf8JsonWriter writer)
        {
            writer.WriteNumber(LastKeyName, LastKey);
            writer.WriteStartArray(SavedName);
            int next = 0;
            foreach ((EntityId entity, int count) in Lists)
            {
                writer.WriteStartArray();
                writer.WriteNumberValue(entity.Value);
                for (int end = next + count; next < end; next++)
                {
                    (ListEntry<T> entry, bool? isDue) = Entries[next];
                    form.WriteRow(writer, entry.Key, entry.Value, isDue);
                }
                writer.WriteEndArray();
            }
            writer.WriteEndArray();
        }
    }
}
