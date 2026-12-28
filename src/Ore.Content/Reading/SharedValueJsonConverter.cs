// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Ore.Content.Reading;

/// <summary>Reads equal numbers, flags and short texts that stay JSON as one value, since each has a document of its own otherwise.</summary>
internal sealed class SharedValueJsonConverter : JsonConverter<JsonElement>
{
    private const int MostBytes = 64;

    // By how it is written, with what tells a text from a number in front.
    private readonly ConcurrentDictionary<string, JsonElement> _values = new(StringComparer.Ordinal);

    /// <summary>Lets go of the values, once most of the content is read.</summary>
    public void Forget() => _values.Clear();

    public override JsonElement Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.Number or JsonTokenType.True or JsonTokenType.False)
            || reader.HasValueSequence || reader.ValueSpan.Length > MostBytes)
        {
            return ReadAsUsual(ref reader, options);
        }
        Span<char> characters = stackalloc char[MostBytes + 1];
        characters[0] = reader.TokenType == JsonTokenType.String ? '"' : ' ';
        ReadOnlySpan<char> written = characters[..(1 + Encoding.Latin1.GetChars(reader.ValueSpan, characters[1..]))];
        if (_values.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(written, out JsonElement known))
        {
            return known;
        }
        string key = written.ToString();
        return _values.GetOrAdd(key, ReadAsUsual(ref reader, options));
    }

    public override void Write(Utf8JsonWriter writer, JsonElement value, JsonSerializerOptions options) => value.WriteTo(writer);

    private static JsonElement ReadAsUsual(ref Utf8JsonReader reader, JsonSerializerOptions options) =>
        JsonMetadataServices.JsonElementConverter.Read(ref reader, typeof(JsonElement), options);
}
