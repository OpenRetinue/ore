// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>Reads a <see cref="ModifierRoll"/> from one number alone, or from an object with <c>least</c>, <c>most</c> and <c>whole</c>.</summary>
public sealed class ModifierRollJsonConverter : JsonConverter<ModifierRoll>
{
    /// <summary>Reads one number as a roll that always gives it. A missing end or another member is a <see cref="JsonException"/>.</summary>
    public override ModifierRoll Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            float only = ReadNumber(ref reader);
            return new(only, only);
        }
        (float? least, float? most, bool whole) = (null, null, false);
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            string member = reader.GetString()!;
            reader.Read();
            switch (member)
            {
                case "least":
                    least = ReadNumber(ref reader);
                    break;
                case "most":
                    most = ReadNumber(ref reader);
                    break;
                case "whole":
                    whole = reader.TokenType is JsonTokenType.True or JsonTokenType.False ? reader.GetBoolean() : throw new JsonException("'whole' is true or false.");
                    break;
                default:
                    throw new JsonException($"There is no member '{member}' here. There are 'least', 'most' and 'whole'.");
            }
        }
        return least is { } from && most is { } to ? new(from, to, whole) : throw new JsonException("A roll is a number, or has 'least' and 'most'.");
    }

    /// <summary>Writes an object with all three.</summary>
    public override void Write(Utf8JsonWriter writer, ModifierRoll value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartObject();
        writer.WriteNumber("least", value.Least);
        writer.WriteNumber("most", value.Most);
        writer.WriteBoolean("whole", value.Whole);
        writer.WriteEndObject();
    }

    private static float ReadNumber(ref Utf8JsonReader reader) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetSingle(out float number) ? number : throw new JsonException("The end of a roll is a number.");
}
