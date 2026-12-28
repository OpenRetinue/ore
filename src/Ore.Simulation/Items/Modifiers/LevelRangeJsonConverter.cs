// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>Reads a <see cref="LevelRange"/> from one level alone, or from an object with <c>least</c> and <c>most</c>, of which each may be left out.</summary>
public sealed class LevelRangeJsonConverter : JsonConverter<LevelRange>
{
    /// <summary>Reads one level as a range of that level alone. Another member than the two is a <see cref="JsonException"/>.</summary>
    public override LevelRange Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        (int least, int most) = (LevelRange.Any.Least, LevelRange.Any.Most);
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            least = most = ReadLevel(ref reader);
        }
        else
        {
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                string member = reader.GetString()!;
                reader.Read();
                switch (member)
                {
                    case "least":
                        least = ReadLevel(ref reader);
                        break;
                    case "most":
                        most = ReadLevel(ref reader);
                        break;
                    default:
                        throw new JsonException($"There is no member '{member}' here. There are 'least' and 'most'.");
                }
            }
        }
        return least >= 0 && most >= least ? new LevelRange(least, most) : throw new JsonException("Levels are 0 or more, and 'most' is not below 'least'.");
    }

    /// <summary>Writes an object with both.</summary>
    public override void Write(Utf8JsonWriter writer, LevelRange value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartObject();
        writer.WriteNumber("least", value.Least);
        writer.WriteNumber("most", value.Most);
        writer.WriteEndObject();
    }

    private static int ReadLevel(ref Utf8JsonReader reader) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int level) ? level : throw new JsonException("A level is a whole number.");
}
