// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Things;

/// <summary>Its owner shows an effect or a sound to whoever comes near, such as a torch, a jet of steam or a swarm of flies. The world only keeps that it is so, and the
/// picture decides who is near and when it plays again. Its <see cref="RuleParameters.While"/> switches it on and off. Content calls it <c>things:cue</c>, and
/// <see cref="PlacedCueRules.AddPlacedCues"/> adds it.</summary>
public sealed record PlacedCue : RuleParameters
{
    /// <summary>What comes before <see cref="What"/> in the <c>while</c> of a cue.</summary>
    public const string Prefix = "placed:";

    /// <summary>What is shown: the cues whose <c>while</c> is <c>placed:</c> and this.</summary>
    public required string What { get; init; }

    /// <summary>How near the middle of the picture has to be, in metres along the ground.</summary>
    public required float Within { get; init; }

    /// <summary>The seconds from one time to the next, for what plays again and again. Without, it lasts.</summary>
    public CueWait? Again { get; init; }

    /// <summary>A number of the world or of the owner, for what plays once each time that this rises.</summary>
    public FactName? Each { get; init; }

    /// <summary>Where it goes to, for what is between two places.</summary>
    [JsonConverter(typeof(CueEndPlaceConverter))]
    public CueEndPlace? To { get; init; }

    /// <summary>Numbers and texts for whoever shows it, such as a height or a colour.</summary>
    public IReadOnlyDictionary<string, JsonElement>? Values { get; init; }
}

/// <summary>A wait that is drawn anew each time.</summary>
/// <param name="Least">The least seconds.</param>
/// <param name="Most">The most seconds.</param>
public sealed record CueWait(float Least, float Most);

/// <summary>A point, or a thing of a level.</summary>
/// <param name="Point">The point, or null for a thing.</param>
/// <param name="Thing">The thing, or null for a point.</param>
public sealed record CueEndPlace(Vector3? Point, DefinitionId? Thing);

/// <summary>Reads <c>[x, y, z]</c> or the id of a thing.</summary>
public sealed class CueEndPlaceConverter : JsonConverter<CueEndPlace>
{
    /// <inheritdoc/>
    public override CueEndPlace Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType == JsonTokenType.StartArray
        ? new(NestedJson.Read<Vector3>(ref reader, options), null)
        : new(null, NestedJson.Read<DefinitionId>(ref reader, options));

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, CueEndPlace value, JsonSerializerOptions options)
    {
        if (value.Point is { } point)
        {
            JsonSerializer.Serialize(writer, point, options);
        }
        else
        {
            JsonSerializer.Serialize(writer, value.Thing, options);
        }
    }
}
