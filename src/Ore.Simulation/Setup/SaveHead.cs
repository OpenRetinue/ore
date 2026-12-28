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

    /// <summary>What is different in the game that runs: the sources of the save in their order, and then the new ones. Nothing is said of a version
    /// that one of the two does not know, nor of <see cref="Engine"/>.</summary>
    /// <param name="now">The head of the game that runs.</param>
    public IReadOnlyList<SourceDifference> Compare(SaveHead now)
    {
        ArgumentNullException.ThrowIfNull(now);
        List<SourceDifference> differences = [];
        ContentSource[] kept = [.. now.Sources.Where(source => Find(Sources, source) is not null)];
        int place = 0;
        foreach (ContentSource saved in Sources)
        {
            if (Find(now.Sources, saved) is not { } current)
            {
                differences.Add(new(SourceChange.Missing, saved, null));
                continue;
            }
            if (saved.Version is not null && current.Version is not null && saved.Version != current.Version)
            {
                differences.Add(new(SourceChange.OtherVersion, saved, current));
            }
            if (place >= kept.Length || !IsSame(kept[place], saved))
            {
                differences.Add(new(SourceChange.OtherPlace, saved, current));
            }
            place++;
        }
        differences.AddRange(now.Sources.Where(source => Find(Sources, source) is null).Select(static source => new SourceDifference(SourceChange.New, null, source)));
        return differences;
    }

    /// <summary>Writes it as JSON in UTF-8.</summary>
    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(this, SaveHeadForms.Default.SaveHead);

    /// <summary>Reads what <see cref="ToJson"/> wrote, also in a later version of ORE that says more.</summary>
    /// <exception cref="JsonException">It is no head of a save.</exception>
    public static SaveHead FromJson(ReadOnlySpan<byte> json) =>
        JsonSerializer.Deserialize(json, SaveHeadForms.Default.SaveHead) ?? throw new JsonException("It is no head of a save.");

    private static ContentSource? Find(IReadOnlyList<ContentSource> sources, ContentSource wanted) => sources.FirstOrDefault(source => IsSame(source, wanted));

    private static bool IsSame(ContentSource one, ContentSource other) => string.Equals(one.Name, other.Name, StringComparison.OrdinalIgnoreCase);
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(SaveHead))]
internal sealed partial class SaveHeadForms : JsonSerializerContext;
