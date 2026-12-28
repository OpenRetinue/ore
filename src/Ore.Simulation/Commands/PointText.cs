// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Simulation.Commands;

/// <summary>A point of a level where content can also name somebody or a thing, written as <c>[x, y, z]</c>.</summary>
public static class PointText
{
    /// <summary>Reads a point, and returns false if the text is none.</summary>
    public static bool TryRead([NotNullWhen(true)] string? text, out Vector3 point)
    {
        point = default;
        if (text?.StartsWith('[') != true)
        {
            return false;
        }
        try
        {
            if (JsonSerializer.Deserialize(text, PointForms.Default.SingleArray) is { Length: 3 } parts)
            {
                point = new Vector3(parts);
                return float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z);
            }
        }
        catch (JsonException)
        {
        }
        return false;
    }
}

[JsonSerializable(typeof(float[]))]
internal sealed partial class PointForms : JsonSerializerContext;

/// <summary>Reads a name, or a point as its text, see <see cref="PointText"/>. A place in any other form of <see cref="WrittenPlace"/>, a number, true and false are read as their text too, for a command that takes a value there.</summary>
public sealed class NameOrPointJsonConverter : JsonConverter<string>
{
    /// <inheritdoc/>
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            return JsonElement.ParseValue(ref reader).GetRawText();
        }
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            return reader.TokenType switch
            {
                JsonTokenType.String => reader.GetString(),
                JsonTokenType.True => "true",
                JsonTokenType.False => "false",
                JsonTokenType.Number => JsonElement.ParseValue(ref reader).GetRawText(),
                _ => throw Unexpected(),
            };
        }
        using JsonDocument array = JsonDocument.ParseValue(ref reader);
        string text = array.RootElement.GetRawText();
        return PointText.TryRead(text, out _) ? text : throw Unexpected();
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (PointText.TryRead(value, out _) || value?.StartsWith('{') == true)
        {
            writer.WriteRawValue(value);
        }
        else
        {
            writer.WriteStringValue(value);
        }
    }

    private static JsonException Unexpected() => new("It is a name or a point [x, y, z].");
}
