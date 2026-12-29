// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;

namespace Ore.Simulation.Setup;

/// <summary>With what a save was made. It is read without the save and without any content, so a menu can say what is missing before the player
/// decides. <see cref="GameSetup.Head"/> is that of the game that runs.</summary>
/// <param name="Engine">The version of ORE.</param>
/// <param name="Sources">The game itself and then its mods, in their order.</param>
public sealed record SaveHead(string Engine, IReadOnlyList<ContentSource> Sources)
{
    internal static string EngineVersion { get; } = typeof(SaveHead).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";

    /// <summary>Writes it as JSON in UTF-8.</summary>
    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(this, SaveHeadForms.Default.SaveHead);

    /// <summary>Reads what <see cref="ToJson"/> wrote, also in a later version of ORE that says more.</summary>
    /// <exception cref="JsonException">It is no head of a save.</exception>
    public static SaveHead FromJson(ReadOnlySpan<byte> json) =>
        JsonSerializer.Deserialize(json, SaveHeadForms.Default.SaveHead) ?? throw new JsonException("It is no head of a save.");
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(SaveHead))]
internal sealed partial class SaveHeadForms : JsonSerializerContext;
