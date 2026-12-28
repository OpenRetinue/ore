// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>The names by which content speaks of entities.</content>
internal sealed partial class RuleRunner
{
    // One whose entity is gone stays until somebody else gets the name.
    private readonly Dictionary<DefinitionId, EntityId> _named = [];

    public bool TryFind(DefinitionId name, out EntityId entity)
    {
        bool isThere = _named.TryGetValue(name, out entity) && Exists(entity);
        entity = isThere ? entity : default;
        return isThere;
    }

    public bool TryGetName(EntityId entity, out DefinitionId name) => Store.TryGet(entity, _schema.Name, out name);

    /// <summary>Whether <see cref="GiveName"/> has given a name, also to somebody who is gone.</summary>
    public bool WasNameGiven(DefinitionId name) => Store.TryFind(World, _schema.GivenNames, name, static (in DefinitionId given, in DefinitionId wanted) => given == wanted, out _);

    public Request<Named> AskToGiveName(in GiveName request, EntityId asker)
    {
        if (request.Name == default)
        {
            throw new ArgumentException("The name is empty.", nameof(request));
        }
        return AskFor(_schema.GiveName, request, asker);
    }

    public void NoteNamed(EntityId entity, DefinitionId name)
    {
        _named[name] = entity;
        Store.Add(World, _schema.GivenNames, name);
    }

    private void EndName(EntityId entity)
    {
        if (TryGetName(entity, out DefinitionId name))
        {
            _named.Remove(name);
            Store.Clear(entity, _schema.Name);
            NoteChange(entity, _schema.Name);
        }
    }

    /// <summary>Lists the names after a load.</summary>
    /// <exception cref="InvalidDataException">Two have the same.</exception>
    public void RegisterNames()
    {
        foreach (EntityId entity in Store.With(_schema.Name))
        {
            DefinitionId name = Store.Get(entity, _schema.Name);
            if (name == default || !_named.TryAdd(name, entity))
            {
                throw new InvalidDataException($"The name '{name}' of {entity} is empty, or somebody else has it too.");
            }
        }
    }
}
