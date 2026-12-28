// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Simulation.Things;

/// <summary>Reads one number, or a list of them.</summary>
public sealed class OneOrMoreSecondsJsonConverter : JsonConverter<IReadOnlyList<float>>
{
    /// <inheritdoc/>
    public override IReadOnlyList<float> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            return [reader.GetSingle()];
        }
        List<float> seconds = [];
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            seconds.Add(reader.GetSingle());
        }
        return seconds;
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, IReadOnlyList<float> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (float seconds in value)
        {
            writer.WriteNumberValue(seconds);
        }
        writer.WriteEndArray();
    }
}
