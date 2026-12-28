// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Content.Reading;

/// <summary>Reads equal short texts as one string, also those of ids and of the keys of tables, since content writes the same names again and again.</summary>
internal sealed class SharedTextJsonConverter : JsonConverter<string>
{
    // A longer one is a sentence, which seldom comes twice.
    private const int MostBytes = 128;

    private readonly ConcurrentDictionary<string, string> _texts = new(StringComparer.Ordinal);

    /// <summary>Reads a text or the key of a table, as one string for all that are equal if the options share them.</summary>
    public static string? Read(ref Utf8JsonReader reader, JsonSerializerOptions options)
    {
        // Options of a save may know no plain text, so that nobody can ask them for its converter.
        for (int index = options.Converters.Count - 1; index >= 0; index--)
        {
            if (options.Converters[index] is SharedTextJsonConverter shared)
            {
                return shared.Share(ref reader);
            }
        }
        return reader.GetString();
    }

    /// <summary>Lets go of the texts, once most of the content is read.</summary>
    public void Forget() => _texts.Clear();

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => Share(ref reader);

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);

    public override string ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => Share(ref reader)!;

    public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WritePropertyName(value);

    private string? Share(ref Utf8JsonReader reader)
    {
        if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.PropertyName) || reader.HasValueSequence || reader.ValueSpan.Length > MostBytes)
        {
            return reader.GetString();
        }
        Span<char> characters = stackalloc char[MostBytes];
        ReadOnlySpan<char> text = characters[..reader.CopyString(characters)];
        if (_texts.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text, out string? known))
        {
            return known;
        }
        string read = text.ToString();
        return _texts.GetOrAdd(read, read);
    }
}
