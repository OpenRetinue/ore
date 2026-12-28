// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Navigation;

/// <summary>Writes a place as <c>[x, y, z]</c>, with the value of its region as a fourth number if it has one.</summary>
public sealed class NavigationPlaceJsonConverter : JsonConverter<NavigationPlace>
{
    /// <summary>Reads <c>[x, y, z]</c>, or four numbers with the value of the region. Anything else is a <see cref="JsonException"/>.</summary>
    public override NavigationPlace Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw Unexpected();
        }
        Vector3 position = default;
        for (int axis = 0; axis < 3; axis++)
        {
            position[axis] = reader.Read() && reader.TokenType == JsonTokenType.Number ? reader.GetSingle() : throw Unexpected();
        }
        NavigationRegion? region = null;
        if (reader.Read() && reader.TokenType == JsonTokenType.Number)
        {
            region = new(reader.TryGetUInt64(out ulong value) ? value : throw Unexpected());
            reader.Read();
        }
        return reader.TokenType == JsonTokenType.EndArray ? new(position, region) : throw Unexpected();
    }

    /// <summary>Writes the place as three numbers, or four if it has a region.</summary>
    public override void Write(Utf8JsonWriter writer, NavigationPlace value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        for (int axis = 0; axis < 3; axis++)
        {
            writer.WriteNumberValue(value.Position[axis]);
        }
        if (value.Region is { } region)
        {
            writer.WriteNumberValue(region.Value);
        }
        writer.WriteEndArray();
    }

    private static JsonException Unexpected() => new("A place is a list of three numbers, or four with its region.");
}
