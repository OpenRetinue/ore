// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Abilities;

/// <summary>Some way off the target or the point, where what an ability creates comes. It is the end of a straight way over the ground in one of several directions, drawn among those
/// that lead far enough and end where there is room.</summary>
public sealed record AbilityPlacement
{
    internal const int MostDirections = 32;

    /// <summary>How far it has to be at least, in metres. It reads the user, and less than 0 counts as 0.</summary>
    public Formula? Least { get; init; }

    /// <summary>How far it is with nothing in the way, in metres. It reads the user. Where it is not above 0, or less than <see cref="Least"/>, there is no room.</summary>
    public required Formula Most { get; init; }

    /// <summary>The directions in degrees: 0 is ahead, and a positive angle turns from +Z toward +X, as a facing does. Content can write a number instead, for so many all round.</summary>
    [JsonConverter(typeof(AbilityDirectionsJsonConverter))]
    public IReadOnlyList<float> Directions { get; init; } = AbilityDirectionsJsonConverter.AllRound(8);

    /// <summary>What the angles of <see cref="Directions"/> are counted from.</summary>
    public AbilityPlacementFrame RelativeTo { get; init; }
}

/// <summary>What a direction is counted from.</summary>
public enum AbilityPlacementFrame
{
    /// <summary>The way that the user looks.</summary>
    User,

    /// <summary>The world, where 0 is +Z.</summary>
    World,
}

/// <summary>Reads a list of angles in degrees, or a number for so many all round.</summary>
public sealed class AbilityDirectionsJsonConverter : JsonConverter<IReadOnlyList<float>>
{
    internal static float[] AllRound(int count) => [.. Enumerable.Range(0, count).Select(index => 360f * index / count)];

    /// <inheritdoc/>
    public override IReadOnlyList<float> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.StartArray ? NestedJson.Read<float[]>(ref reader, options)
            : reader.TryGetInt32(out int count) && count is > 0 and <= AbilityPlacement.MostDirections ? AllRound(count)
            : throw new JsonException($"It is a list of angles in degrees, or a number from 1 to {AbilityPlacement.MostDirections} for so many all round.");

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, IReadOnlyList<float> value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value.ToArray(), options);
}
