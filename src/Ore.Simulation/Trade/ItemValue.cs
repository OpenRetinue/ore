// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Trade;

/// <summary>What one of an item is worth. Content writes one number, as in <c>10 + 4 * item_level</c>, or one for each amount, as in
/// <c>{ "gold": 100, "iron": 5 }</c>. The formulas read the item itself. In a game all items do it in the same way.</summary>
[JsonConverter(typeof(ItemValueJsonConverter))]
public sealed record ItemValue : IHoldsFormulas
{
    /// <summary>The one number, which a price reads as <c>item.value</c>, or null.</summary>
    public Formula? Number { get; init; }

    /// <summary>The numbers by the ids of the amounts, which a price reads as <c>item.value_in(iron)</c>.</summary>
    public OrderedDictionary<string, Formula> In { get; init; } = [];

    IEnumerable<Formula> IHoldsFormulas.Formulas => Number is null ? In.Values : [Number];
}

/// <summary>Reads the value of an item from a formula, or from an object with one for each amount.</summary>
public sealed class ItemValueJsonConverter : JsonConverter<ItemValue>
{
    /// <inheritdoc/>
    public override ItemValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.StartObject
            ? new() { In = WithoutNull(NestedJson.Read<OrderedDictionary<string, Formula>>(ref reader, options)) }
            : new() { Number = NestedJson.Read<Formula>(ref reader, options) };

    private static OrderedDictionary<string, Formula> WithoutNull(OrderedDictionary<string, Formula> values) =>
        values.ContainsValue(null!) ? throw new JsonException("A value in an amount cannot be null.") : values;

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ItemValue value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Number is { } number)
        {
            JsonSerializer.Serialize(writer, number, options);
        }
        else
        {
            JsonSerializer.Serialize(writer, value.In, options);
        }
    }
}
