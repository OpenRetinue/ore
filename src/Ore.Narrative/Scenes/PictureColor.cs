// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Narrative.Scenes;

/// <summary>A colour as content writes it: <c>black</c>, <c>white</c> or <c>#rrggbb</c>.</summary>
internal static class PictureColor
{
    public const string Expected = "A colour is 'black', 'white' or '#rrggbb'.";

    /// <summary>Reads one, with red, green and blue from 0 to 1.</summary>
    public static bool TryRead(ReadOnlySpan<char> text, out Vector3 color)
    {
        color = text is "white" ? Vector3.One : Vector3.Zero;
        if (text is "black" or "white")
        {
            return true;
        }
        if (text.Length != 7 || text[0] != '#' || !uint.TryParse(text[1..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value))
        {
            return false;
        }
        color = new Vector3(value >> 16, (value >> 8) & byte.MaxValue, value & byte.MaxValue) / byte.MaxValue;
        return true;
    }

    public static string Write(Vector3 color)
    {
        return $"#{Part(color.X)}{Part(color.Y)}{Part(color.Z)}";

        static string Part(float share) => ((byte)MathF.Round(Math.Clamp(share, 0, 1) * byte.MaxValue)).ToString("x2", CultureInfo.InvariantCulture);
    }
}

/// <summary>Reads a colour as <c>black</c>, <c>white</c> or <c>#rrggbb</c>.</summary>
public sealed class PictureColorJsonConverter : JsonConverter<Vector3>
{
    /// <inheritdoc/>
    public override Vector3 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String && PictureColor.TryRead(reader.GetString(), out Vector3 color) ? color : throw new JsonException(PictureColor.Expected);

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Vector3 value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(PictureColor.Write(value));
    }
}
