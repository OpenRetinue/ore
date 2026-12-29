// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;

namespace Ore.Simulation.Definitions;

/// <summary>Gives formulas the values of <see cref="LootOddsOptions.Values"/>, and notes what they read that is not there.</summary>
internal sealed class LootValues(FactNames names, IReadOnlyDictionary<string, float> values) : IFormulaScope
{
    private readonly FactNames _names = names;
    private readonly IReadOnlyDictionary<string, float> _values = values;

    public SortedSet<string> Missing { get; } = new(StringComparer.Ordinal);

    public float ValueOf(int variable) => Read(_names.Variables[variable].Name);

    public float BaseOf(int variable) => Read($"base({_names.Variables[variable].Name})");

    public float ValueOf(int functionIndex, IDefinition argument) => Read($"{_names.Functions[functionIndex].Name}({argument.Id})");

    public float ValueOf(int functionIndex, IDefinition first, IDefinition second) => Read($"{_names.Functions[functionIndex].Name}({first.Id}, {second.Id})");

    private float Read(string name)
    {
        if (!_values.TryGetValue(name, out float value))
        {
            Missing.Add(name);
        }
        return value;
    }
}
