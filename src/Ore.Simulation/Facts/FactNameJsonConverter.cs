// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Simulation.Facts;

internal sealed class FactNameJsonConverter(FactNames names) : JsonConverter<FactName>
{
    private readonly FactNames _names = names;

    public override FactName Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string text = reader.TokenType == JsonTokenType.String ? reader.GetString()! : throw new JsonException("The name of a fact is a text.");
        return _names.Find(text) ?? throw new JsonException($"There is no fact '{text}'.");
    }

    public override void Write(Utf8JsonWriter writer, FactName value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
