// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Content;

namespace Ore.Narrative.Scenes;

/// <summary>The light of the world, such as that of an evening, a cave or a whole day. What it leaves out is as in the usual light.</summary>
public sealed record Lighting : IDefinition
{
    /// <summary>In place of an id: the light without a scene.</summary>
    internal const string Usual = "usual";

    /// <summary>The name by which <see cref="SceneStep.Light"/> calls it.</summary>
    public required DefinitionId Id { get; init; }

    /// <summary>The light that comes from one side.</summary>
    public SunLight? Sun { get; init; }

    /// <summary>The light that comes from all sides.</summary>
    public AmbientLight? Ambient { get; init; }

    /// <summary>What is seen behind everything.</summary>
    public BackgroundLight? Background { get; init; }

    /// <summary>The fog.</summary>
    public FogLight? Fog { get; init; }

    /// <summary>How bright the whole picture is. 1 is as it is.</summary>
    public float? Exposure { get; init; }

    /// <summary>In place of all else: which lights it goes through in a day, by their hours.</summary>
    public IReadOnlyList<HourLight>? Hours { get; init; }

    internal static IEnumerable<DefinitionFault> FindFaults(Lighting light)
    {
        if (light.Id == new DefinitionId(Usual))
        {
            yield return new("$.id", $"'{Usual}' stands for the light without a scene.");
        }
        if (light.Hours is { } hours)
        {
            foreach (DefinitionFault fault in FindFaultsOfHours(light, hours))
            {
                yield return fault;
            }
        }
        if (light.Sun?.From is { } from && !(from.LengthSquared() > 0 && float.IsFinite(from.LengthSquared())))
        {
            yield return new("$.sun.from", "It is a direction, and not [0, 0, 0].");
        }
        foreach ((string path, float? value) in new[]
        {
            ("$.sun.strength", light.Sun?.Strength), ("$.ambient.strength", light.Ambient?.Strength), ("$.background.strength", light.Background?.Strength),
            ("$.fog.density", light.Fog?.Density), ("$.fog.begin", light.Fog?.Begin), ("$.exposure", light.Exposure),
        })
        {
            if (value is { } given && !(given >= 0 && float.IsFinite(given)))
            {
                yield return new(path, "It is 0 or more.");
            }
        }
        if (light.Fog is { } fog && (fog.End is { } end ? fog.Density is not null || !(end > (fog.Begin ?? 0) && float.IsFinite(end)) : fog.Begin is not null))
        {
            yield return new("$.fog", "A fog has either 'density' or 'end', and 'end' is above 'begin', which goes with it.");
        }
    }

    private static IEnumerable<DefinitionFault> FindFaultsOfHours(Lighting light, IReadOnlyList<HourLight> hours)
    {
        if (hours.Count == 0 || light is not { Sun: null, Ambient: null, Background: null, Fog: null, Exposure: null })
        {
            yield return new("$.hours", "A light by the hour has one entry or more and nothing else, since the lights of its entries say the rest.");
        }
        for (int index = 0; index < hours.Count; index++)
        {
            if (!(hours[index].At is >= 0 and < 24 && (index == 0 || hours[index].At > hours[index - 1].At)))
            {
                yield return new($"$.hours[{index}].at", "It is from 0 to below 24, and later than the one before.");
            }
            if (hours[index].Light.TryGet(out Lighting? one) && one.Hours is not null)
            {
                yield return new($"$.hours[{index}].light", $"'{one.Id}' goes by the hour itself.");
            }
        }
    }
}

/// <summary>What a <see cref="Lighting"/> is at one hour. Until the next one it goes over to that evenly.</summary>
public sealed record HourLight
{
    /// <summary>The hour, from 0 to below 24, with a fraction.</summary>
    public required double At { get; init; }

    /// <summary>The light, which has no <see cref="Lighting.Hours"/> of its own.</summary>
    public required DefinitionReference<Lighting> Light { get; init; }
}

/// <summary>The light of a <see cref="Lighting"/> that comes from one side.</summary>
public sealed record SunLight
{
    /// <summary>The direction from which it shines, of any length but 0.</summary>
    public Vector3? From { get; init; }

    /// <summary>Its colour, with red, green and blue from 0 to 1 as on a screen.</summary>
    [JsonConverter(typeof(PictureColorJsonConverter))]
    public Vector3? Color { get; init; }

    /// <summary>How strong it is.</summary>
    public float? Strength { get; init; }
}

/// <summary>The light of a <see cref="Lighting"/> that comes from all sides.</summary>
public sealed record AmbientLight
{
    /// <inheritdoc cref="SunLight.Color"/>
    [JsonConverter(typeof(PictureColorJsonConverter))]
    public Vector3? Color { get; init; }

    /// <summary>How strong it is.</summary>
    public float? Strength { get; init; }
}

/// <summary>What is seen behind everything in a <see cref="Lighting"/>.</summary>
public sealed record BackgroundLight
{
    /// <summary>The colour of a plain background, as <see cref="SunLight.Color"/>. A sky keeps its own.</summary>
    [JsonConverter(typeof(PictureColorJsonConverter))]
    public Vector3? Color { get; init; }

    /// <summary>How bright it is, also a sky.</summary>
    public float? Strength { get; init; }
}

/// <summary>The fog of a <see cref="Lighting"/>.</summary>
public sealed record FogLight
{
    /// <inheritdoc cref="SunLight.Color"/>
    [JsonConverter(typeof(PictureColorJsonConverter))]
    public Vector3? Color { get; init; }

    /// <summary>How dense it is, the same everywhere. At 0 there is none.</summary>
    public float? Density { get; init; }

    /// <summary>How many metres from the camera it begins, with <see cref="End"/>. Without it, it begins at the camera.</summary>
    public float? Begin { get; init; }

    /// <summary>How many metres from the camera it hides everything, in place of <see cref="Density"/>.</summary>
    public float? End { get; init; }
}
