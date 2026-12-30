// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Simulation.Saves;

namespace Ore.Simulation.State;

/// <summary>
/// A copy of the state of a simulation, or of a group taken out of it. Another thread can write it as a save while the
/// simulation goes on. It can be filled again, which then needs no new memory.
/// </summary>
public sealed class StateSnapshot
{
    private readonly StateSchema _schema;
    private readonly IStateCopy[] _copies;
    private readonly List<EntityId> _entities = [];
    private uint _lastSerial;

    internal StateSnapshot(StateSchema schema)
    {
        _schema = schema;
        _copies = new IStateCopy[schema.Kinds.Length];
        foreach (StateKind kind in schema.Kinds)
        {
            _copies[kind.Index] = kind.CreateStore().CreateCopy();
        }
    }

    internal IReadOnlyList<EntityId> Entities => _entities;

    /// <summary>Empties the snapshot for a new copy, and returns the entities to fill in.</summary>
    internal List<EntityId> Begin(StateSchema schema, uint lastSerial)
    {
        if (!ReferenceEquals(schema, _schema))
        {
            throw new ArgumentException("The snapshot was made for another schema.", nameof(schema));
        }
        _lastSerial = lastSerial;
        _entities.Clear();
        foreach (IStateCopy copy in _copies)
        {
            copy.Clear();
        }
        return _entities;
    }

    internal IStateCopy CopyOf(StateKind kind) => _copies[kind.Index];

    /// <summary>Writes the save as JSON in UTF-8, also on another thread.</summary>
    public byte[] ToJson() => SaveText.Write(Write);

    /// <summary>Writes the save as one JSON object.</summary>
    public void Write(Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartObject();
        writer.WriteNumber(SavedState.FormatName, SavedState.Format);
        writer.WriteNumber(SavedState.LastSerialName, _lastSerial);
        writer.WriteStartArray(SavedState.EntitiesName);
        foreach (EntityId entity in _entities)
        {
            writer.WriteNumberValue(entity.Value);
        }
        writer.WriteEndArray();
        writer.WriteStartObject(SavedState.StatesName);
        foreach (StateKind kind in _schema.Kinds)
        {
            writer.WriteStartObject(kind.Name);
            writer.WriteNumber("version", kind.Version);
            _copies[kind.Index].Write(writer);
            writer.WriteEndObject();
        }
        writer.WriteEndObject();
        writer.WriteEndObject();
    }
}
