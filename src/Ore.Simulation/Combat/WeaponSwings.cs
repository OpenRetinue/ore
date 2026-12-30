// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Definitions;

namespace Ore.Simulation.Combat;

/// <summary>The ways to strike with a weapon. Content writes a list, which counts for everybody, or a name such as <c>one_handed</c>, for which whoever strikes has a list in
/// <see cref="EntityDefinition.WeaponSwings"/>.</summary>
[JsonConverter(typeof(WeaponSwingsJsonConverter))]
public sealed record WeaponSwings : IHoldsFormulas
{
    /// <summary>The name, or null for those of the weapon itself.</summary>
    public DefinitionId? Name { get; init; }

    /// <summary>Those of the weapon itself, or none if all are alike or it has a <see cref="Name"/>.</summary>
    public IReadOnlyList<WeaponSwing> Own { get; init; } = [];

    IEnumerable<Formula> IHoldsFormulas.Formulas => Own.SelectMany(static swing => swing.Formulas).Select(static one => one.Formula);
}

/// <summary>Reads the swings of a weapon from a list or from a name.</summary>
public sealed class WeaponSwingsJsonConverter : JsonConverter<WeaponSwings>
{
    /// <inheritdoc/>
    public override WeaponSwings Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.String => new() { Name = NestedJson.Read<DefinitionId>(ref reader, options) },
        JsonTokenType.StartArray => new() { Own = WithoutNull(NestedJson.Read<WeaponSwing[]>(ref reader, options)) },
        _ => throw new JsonException("The swings of a weapon are a list, or a name for which whoever strikes has a list in 'weaponSwings'."),
    };

    private static WeaponSwing[] WithoutNull(WeaponSwing[] swings) => swings.Contains(null) ? throw new JsonException("A swing cannot be null.") : swings;

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, WeaponSwings value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Name is { } name)
        {
            JsonSerializer.Serialize(writer, name, options);
        }
        else
        {
            JsonSerializer.Serialize(writer, value.Own, options);
        }
    }
}
