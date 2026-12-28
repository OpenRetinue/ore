// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content.Reading;

namespace Ore.Content;

/// <summary>Reads and writes an id as a JSON string, and as the key of a table.</summary>
public sealed class DefinitionIdJsonConverter : JsonConverter<DefinitionId>
{
    /// <summary>Reads an id from a JSON string. Anything else, and an id that is refused, is a <see cref="JsonException"/>.</summary>
    public override DefinitionId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String
            ? IdOf(SharedTextJsonConverter.Read(ref reader, options))
            : throw new JsonException($"An id is a string, not {reader.TokenType}.");

    /// <summary>Writes the name as a JSON string. The default, which could not be read again, is a <see cref="JsonException"/>.</summary>
    public override void Write(Utf8JsonWriter writer, DefinitionId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(TextOf(value));

    /// <summary>Reads an id from the key of a table.</summary>
    public override DefinitionId ReadAsPropertyName(
        ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => IdOf(SharedTextJsonConverter.Read(ref reader, options));

    /// <summary>Writes the name as the key of a table. The default is a <see cref="JsonException"/>.</summary>
    public override void WriteAsPropertyName(
        Utf8JsonWriter writer, DefinitionId value, JsonSerializerOptions options) =>
        writer.WritePropertyName(TextOf(value));

    private static string TextOf(DefinitionId id) => id != default
        ? id.Value
        : throw new JsonException("An id that names nothing cannot be written. What may have none is a 'DefinitionId?'.");

    private static DefinitionId IdOf(string? text)
    {
        try
        {
            return new DefinitionId(text!);
        }
        catch (ArgumentException error)
        {
            throw new JsonException(error.Message, error);
        }
    }
}
