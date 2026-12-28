// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>The saved state of one kind, and the entities it belongs to.</summary>
internal readonly struct StateReader(StateKind kind, JsonElement saved, EntityTable entities, EntityKinds kinds)
{
    public JsonElement.ArrayEnumerator Rows(string name) => saved.GetProperty(name).EnumerateArray();

    public ulong ReadNumber(string name) => saved.GetProperty(name).GetUInt64();

    /// <summary>Reads the identifier of an entity that has the state, and is not in a set yet.</summary>
    /// <exception cref="InvalidDataException">The entity is not in the save, or is in the set.</exception>
    public EntityId ReadNewOwner(JsonElement identifier, EntitySet owners)
    {
        EntityId owner = Read(identifier);
        if (owners.Contains(owner))
        {
            throw new InvalidDataException($"The entity {owner} has the state twice.");
        }
        kinds.Add(owner, kind.Index);
        return owner;
    }

    /// <summary>Reads the target of a link.</summary>
    /// <exception cref="InvalidDataException">The target is not in the save.</exception>
    public EntityId ReadTarget(JsonElement identifier)
    {
        EntityId target = Read(identifier);
        kinds.Add(target, kind.Index);
        return target;
    }

    private EntityId Read(JsonElement identifier)
    {
        EntityId entity = new(identifier.GetUInt64());
        return entities.Contains(entity) ? entity : throw new InvalidDataException($"The entity {entity} is not in the save.");
    }
}
