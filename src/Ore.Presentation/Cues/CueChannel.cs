// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;

namespace Ore.Presentation.Cues;

/// <summary>How an effect ends when what it shows ends.</summary>
public enum CueEnd
{
    /// <summary>It is removed.</summary>
    AtOnce,

    /// <summary>Nothing new is made and what is there runs out.</summary>
    Fades,
}

/// <summary>What one cue names for one of the clip, the sound or the effect, or that nothing is to be shown there. The names are those of
/// the host, which alone knows what is behind one.</summary>
/// <param name="Name">The name, or null for silence, which stops a cue that is farther away from naming one.</param>
/// <param name="At">Where on the body, such as a bone, for what is shown.</param>
/// <param name="Ends">How it ends.</param>
public sealed record CueChannel(string? Name, string? At = null, CueEnd Ends = CueEnd.AtOnce)
{
    /// <summary>A channel that is silent, which stops a cue that is farther away from naming one.</summary>
    public static CueChannel Silence { get; } = new((string?)null);

    /// <summary>How loud a sound is that content asks for with <c>play_sound</c>, as a factor beside what the game says of it. It is 1 for a cue.</summary>
    public float Volume { get; init; } = 1;

    /// <summary>How high and fast such a sound is, as a factor of the same kind.</summary>
    public float Pitch { get; init; } = 1;

    /// <summary>Whether the channel is silent, that is, names nothing.</summary>
    public bool IsSilence => Name is null;
}

/// <summary>Reads a channel from a name, from <c>{ "what": ..., "at": ..., "stops": "atOnce" | "fades" }</c>, or from null.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Named by the JsonConverter attributes of CueDefinition.")]
[ShortForm("what")]
internal sealed class CueChannelConverter : JsonConverter<CueChannel>
{
    private sealed record Written
    {
        public required string What { get; init; }

        public string? At { get; init; }

        public CueEnd Stops { get; init; }
    }

    public override bool HandleNull => true;

    public override CueChannel Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Null:
                return CueChannel.Silence;
            case JsonTokenType.String:
                return new CueChannel(reader.GetString());
        }
        Written written = NestedJson.Read<Written>(ref reader, options);
        return new CueChannel(written.What, written.At, written.Stops);
    }

    public override void Write(Utf8JsonWriter writer, CueChannel value, JsonSerializerOptions options)
    {
        if (value.IsSilence)
        {
            writer.WriteNullValue();
        }
        else if (value.At is null && value.Ends == CueEnd.AtOnce)
        {
            writer.WriteStringValue(value.Name);
        }
        else
        {
            JsonSerializer.Serialize(writer, new Written { What = value.Name!, At = value.At, Stops = value.Ends }, options);
        }
    }
}
