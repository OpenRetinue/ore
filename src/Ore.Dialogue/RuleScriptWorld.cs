// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue;

/// <summary>Reads the world for one run of a script, and collects what it changes.</summary>
internal sealed class RuleScriptWorld(
    FactNames names, FactScope scope, RandomNumbers random, Func<string, float> getCount, Func<Type, DefinitionId, IDefinition?> findDefinition)
    : IScriptWorld
{
    // By whose fact it is, since somebody can have several roles.
    private readonly Dictionary<(FactDefinition Fact, EntityId Of), float> _set = [];

    public RandomNumbers Random { get; } = random;

    /// <summary>In the order in which they were set.</summary>
    public List<SetFact> Facts { get; } = [];

    public Dictionary<string, float> Counts { get; } = new(StringComparer.Ordinal);

    public float Read(string name) =>
        names.Find(name) is { } fact && (fact.Role is null || scope.Has(fact.Role)) && _set.TryGetValue((fact.Fact, OwnerOf(fact)), out float value) ? value : scope.Read(name);

    private EntityId OwnerOf(FactName fact) => fact.Role is { } role ? scope[role] : default;

    public float Ask(string name, string id, string? second = null)
    {
        FormulaFunction function = names.Functions.FirstOrDefault(one => one.Name == name) ?? throw new KeyNotFoundException($"There is no function '{name}'.");
        return scope.Ask(name, Find(function.Argument, id), function.Second is { } kind ? Find(kind, second ?? "") : null);
    }

    private IDefinition Find(Type kind, string id) =>
        (DefinitionId.TryCreate(id, out DefinitionId named) ? findDefinition(kind, named) : null) ?? throw new KeyNotFoundException($"There is no {kind.Name} '{id}'.");

    public bool IsHere(string role) => scope.Has(role);

    public void SetFact(string name, float value)
    {
        FactName fact = names.Find(name) ?? throw new KeyNotFoundException($"There is no fact '{name}'.");
        EntityId of = OwnerOf(fact);
        _set[(fact.Fact, of)] = fact.Fact.OnlyRises ? MathF.Max(Read(name), value) : value;
        Facts.Add(new SetFact(fact.Fact, value, of));
    }

    public float GetCount(string name) => Counts.TryGetValue(name, out float count) ? count : getCount(name);

    public void SetCount(string name, float count) => Counts[name] = count;
}
