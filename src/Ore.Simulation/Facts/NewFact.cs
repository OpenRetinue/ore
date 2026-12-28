// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Facts;

/// <summary>A fact that a new entity has from the start. Nobody is told that it has changed.</summary>
/// <param name="Fact">A fact of an actor.</param>
/// <param name="Value">The value, as <see cref="FactDefinition"/> says.</param>
public readonly record struct NewFact(FactDefinition Fact, float Value);

/// <summary>Such facts among the states of a new entity.</summary>
internal sealed class NewFactsValue(ListKind<FactEntry> kind, IReadOnlyList<NewFact> facts) : StateValue
{
    public override StateKind Kind => kind;

    internal override void GiveTo(EntityStore store, EntityId entity)
    {
        foreach (NewFact fact in facts)
        {
            if (fact.Value != fact.Fact.DefaultValue)
            {
                store.Add(entity, kind, FactEntry.Of(fact.Fact, fact.Value));
            }
        }
    }
}

/// <summary>Facts from a record. One that it does not name stays as content gives it.</summary>
internal sealed class KeptFactsValue(ListKind<FactEntry> kind, FactNames? names, IReadOnlyList<FactEntry> facts) : StateValue
{
    public override StateKind Kind => kind;

    internal override void GiveTo(EntityStore store, EntityId entity)
    {
        foreach (FactEntry fact in facts)
        {
            Remove(store, entity, fact.Name);
            if (!(names?.FactOf(fact.Name) is { } definition && fact.TryGetValue(definition, out float value) && value == definition.DefaultValue))
            {
                store.Add(entity, kind, fact);
            }
        }
    }

    private void Remove(EntityStore store, EntityId entity, string name)
    {
        foreach (ListEntry<FactEntry> entry in store.Entries(entity, kind))
        {
            if (entry.Value.Name == name)
            {
                store.Remove(entity, kind, entry.Key);
                return;
            }
        }
    }
}
