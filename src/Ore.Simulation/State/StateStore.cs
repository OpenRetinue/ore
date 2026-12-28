// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>The values of one kind, and when they fall due.</summary>
internal sealed class StateStore<T>(StateKind<T> kind) : IStateStore
    where T : struct
{
    private const string SavedName = "values";

    private readonly StateSet<T> _values = new();
    private readonly DueTimes<T>? _due = kind.Form.CreateDueTimes();

    public EntitySet Entities => _values;

    public bool TryGet(EntityId entity, out T value) => _values.TryGet(entity, out value);

    public void Set(EntityId entity, in T value)
    {
        _due?.Set(new DueEntry(entity, Key: 0), value);
        _values.Set(entity, value);
    }

    public bool Remove(EntityId entity)
    {
        _due?.Clear(new DueEntry(entity, Key: 0));
        return _values.Remove(entity);
    }

    /// <inheritdoc cref="DueTimes{T}.TryTake"/>
    public bool TryTakeDue(long tick, out EntityId entity)
    {
        bool found = (_due ?? throw kind.HasNoDueTimes()).TryTake(tick, out DueEntry entry);
        entity = entry.Entity;
        return found;
    }

    public bool AreAlike(EntityId one, EntityId other) =>
        _values.TryGet(one, out T value) == _values.TryGet(other, out T others) && EqualityComparer<T>.Default.Equals(value, others);

    public void Repeat(EntityId from, EntityId to)
    {
        _values.TryGet(from, out T value);
        Set(to, value);
    }

    public bool GrowAhead() => _due?.GrowAhead() ?? false;

    public IStateCopy CreateCopy() => new Copy(kind.Form);

    public void CopyTo(IStateCopy copy, ReadOnlySpan<EntityId> entities)
    {
        List<(EntityId Entity, T Value, bool? IsDue)> rows = ((Copy)copy).Rows;
        foreach (EntityId entity in entities)
        {
            if (_values.TryGet(entity, out T value))
            {
                rows.Add((entity, value, _due?.Contains(new DueEntry(entity, Key: 0))));
            }
        }
    }

    public void Read(StateReader reader)
    {
        foreach (JsonElement row in reader.Rows(SavedName))
        {
            EntityId entity = reader.ReadNewOwner(row[0], _values);
            T value = kind.Form.Read(row[1]);
            _values.Set(entity, value);
            _due?.Restore(new DueEntry(entity, Key: 0), value, row);
        }
    }

    private sealed class Copy(ValueForm<T> form) : IStateCopy
    {
        public List<(EntityId Entity, T Value, bool? IsDue)> Rows { get; } = [];

        public void Clear() => Rows.Clear();

        public void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartArray(SavedName);
            foreach ((EntityId entity, T value, bool? isDue) in Rows)
            {
                form.WriteRow(writer, entity.Value, value, isDue);
            }
            writer.WriteEndArray();
        }
    }
}
