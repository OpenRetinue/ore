// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>The entities that have a flag.</summary>
internal sealed class FlagStore : IStateStore
{
    private const string SavedName = "entities";

    public EntitySet Entities { get; } = new();

    public bool Remove(EntityId entity) => Entities.Remove(entity);

    public bool AreAlike(EntityId one, EntityId other) => Entities.Contains(one) == Entities.Contains(other);

    public void Repeat(EntityId from, EntityId to) => Entities.Add(to);

    public IStateCopy CreateCopy() => new Copy();

    public void CopyTo(IStateCopy copy, ReadOnlySpan<EntityId> entities)
    {
        foreach (EntityId entity in entities)
        {
            if (Entities.Contains(entity))
            {
                ((Copy)copy).Entities.Add(entity);
            }
        }
    }

    public void Read(StateReader reader)
    {
        foreach (JsonElement saved in reader.Rows(SavedName))
        {
            Entities.Add(reader.ReadNewOwner(saved, Entities));
        }
    }

    private sealed class Copy : IStateCopy
    {
        public List<EntityId> Entities { get; } = [];

        public void Clear() => Entities.Clear();

        public void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartArray(SavedName);
            foreach (EntityId entity in Entities)
            {
                writer.WriteNumberValue(entity.Value);
            }
            writer.WriteEndArray();
        }
    }
}
