// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;

using Ore.Simulation.Actors;

namespace Ore.Simulation.Combat;

/// <summary>Writes the parts of a blow as an array of <c>{ "kind", "least", "most", "chance" }</c>. Without a chance, a part is
/// always there.</summary>
public sealed class HarmRangesJsonConverter : JsonConverter<HarmList<HarmRange>>
{
    /// <inheritdoc/>
    public override HarmList<HarmRange> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var saved = JsonDocument.ParseValue(ref reader);
        try
        {
            HarmRange[] parts = [.. saved.RootElement.EnumerateArray().Select(part => new HarmRange(
                KindOf(part.GetProperty("kind").GetString()),
                part.GetProperty("least").GetDouble(),
                part.GetProperty("most").GetDouble(),
                part.TryGetProperty("chance", out JsonElement chance) ? chance.GetDouble() : 1))];
            return HarmList.Create<HarmRange>(parts);
        }
        catch (Exception error) when (
            error is InvalidOperationException or KeyNotFoundException or FormatException or ArgumentException)
        {
            throw new JsonException($"The parts of a blow cannot be read: {error.Message}", error);
        }
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, HarmList<HarmRange> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (HarmRange part in value)
        {
            writer.WriteStartObject();
            writer.WriteString("kind", part.Kind.Value);
            writer.WriteNumber("least", part.Least);
            writer.WriteNumber("most", part.Most);
            writer.WriteNumber("chance", part.Chance);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    // A part without a kind has an empty name, which is no id.
    private static DefinitionId KindOf(string? name) => string.IsNullOrEmpty(name) ? default : new DefinitionId(name);
}
