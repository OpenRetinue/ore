// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>Reads and writes a fixed number of components as a JSON array.</summary>
internal static class FloatArrayJson
{
    public static void Read(ref Utf8JsonReader reader, scoped Span<float> components)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw Unexpected(components.Length);
        }
        foreach (ref float component in components)
        {
            if (!reader.Read() || !TryReadNumber(ref reader, out component))
            {
                throw Unexpected(components.Length);
            }
        }
        if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray)
        {
            throw Unexpected(components.Length);
        }
    }

    public static void Write(Utf8JsonWriter writer, ReadOnlySpan<float> components)
    {
        writer.WriteStartArray();
        foreach (float component in components)
        {
            if (float.IsFinite(component))
            {
                writer.WriteNumberValue(component);
            }
            else
            {
                writer.WriteStringValue(component.ToString(CultureInfo.InvariantCulture));
            }
        }
        writer.WriteEndArray();
    }

    // JSON has no number for these, and .NET uses the same names for them elsewhere.
    private static bool TryReadNumber(ref Utf8JsonReader reader, out float number)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            number = reader.GetSingle();
            return true;
        }
        number = reader.TokenType != JsonTokenType.String ? 0
            : reader.ValueTextEquals("NaN") ? float.NaN
            : reader.ValueTextEquals("Infinity") ? float.PositiveInfinity
            : reader.ValueTextEquals("-Infinity") ? float.NegativeInfinity
            : 0;
        return !float.IsFinite(number);
    }

    private static JsonException Unexpected(int count) => new($"A list of {count} numbers is expected.");
}
