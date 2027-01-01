// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;

namespace Ore.Simulation.Abilities;

/// <summary>Where shots begin: at the user, at the target, above it, or at a place of a level.</summary>
[JsonConverter(typeof(ShotOriginJsonConverter))]
public readonly record struct ShotOrigin
{
    private readonly string? _word;

    private ShotOrigin(string word) => _word = word;

    /// <summary>At the user.</summary>
    public static ShotOrigin User => default;

    /// <summary>At the middle of the target, whom they pass over. If the target has died or is gone by then, where they were.</summary>
    public static ShotOrigin Target { get; } = new("target");

    /// <summary>Above what they are aimed at, by <see cref="AbilityShooting.Height"/>.</summary>
    public static ShotOrigin Above { get; } = new("above");

    /// <summary>The thing of a level at whose middle they begin, or null. They pass over it.</summary>
    public DefinitionId? Thing { get; private init; }

    /// <summary>The point at which they begin, or null.</summary>
    public Vector3? Point { get; private init; }

    /// <summary>Whether it is a <see cref="Thing"/> or a <see cref="Point"/>.</summary>
    public bool IsPlace => Thing is not null || Point is not null;

    /// <summary>At a thing of a level.</summary>
    public static ShotOrigin At(DefinitionId thing) => new() { Thing = thing };

    /// <summary>At a point.</summary>
    public static ShotOrigin At(Vector3 point) => new() { Point = point };

    internal static ShotOrigin Of(string word) => word switch
    {
        "user" => User,
        "target" => Target,
        "above" => Above,
        _ => At(new DefinitionId(word)),
    };

    internal string Word => _word ?? Thing?.Value ?? "user";
}

/// <summary>Reads <c>user</c>, <c>target</c>, <c>above</c>, the id of a thing or a point <c>[x, y, z]</c>.</summary>
public sealed class ShotOriginJsonConverter : JsonConverter<ShotOrigin>
{
    /// <inheritdoc/>
    public override ShotOrigin Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType == JsonTokenType.StartArray
        ? ShotOrigin.At(NestedJson.Read<Vector3>(ref reader, options))
        : ShotOrigin.Of(NestedJson.Read<DefinitionId>(ref reader, options).Value);

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, ShotOrigin value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (value.Point is { } point)
        {
            JsonSerializer.Serialize(writer, point, options);
        }
        else
        {
            writer.WriteStringValue(value.Word);
        }
    }
}
