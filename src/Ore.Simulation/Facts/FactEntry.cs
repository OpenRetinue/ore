// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;

namespace Ore.Simulation.Facts;

/// <summary>A fact that does not have its default, as it is saved. A choice is saved by its name, so that content can order the names
/// anew.</summary>
internal readonly record struct FactEntry(string Name, FactType Type, float Number, string? Choice)
{
    public static FactEntry Of(FactDefinition fact, float value) => fact.Type == FactType.Choice
        ? new(fact.Id.Value, fact.Type, 0, fact.Values![(int)value])
        : new(fact.Id.Value, fact.Type, value, null);

    /// <summary>The value, or false when the definition has changed so that it no longer fits.</summary>
    public bool TryGetValue(FactDefinition fact, out float value)
    {
        value = Number;
        return Type == fact.Type && (Type == FactType.Choice ? fact.TryGetValue(Choice ?? "", out value) : fact.Fits(value));
    }

    public override string ToString() => Type switch
    {
        FactType.Flag => Number != 0 ? "on" : "off",
        FactType.Number => Number.ToString(CultureInfo.InvariantCulture),
        _ => Choice ?? "",
    };
}
