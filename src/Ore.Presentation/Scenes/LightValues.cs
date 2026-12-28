// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Narrative.Scenes;

namespace Ore.Presentation.Scenes;

/// <summary>All that a <see cref="Lighting"/> can change, as it is seen. Colours have red, green and blue from 0 to 1.</summary>
public readonly record struct LightValues
{
    /// <summary>The direction from which the sun shines, of length 1.</summary>
    public Vector3 SunFrom { get; init; }

    /// <summary>The colour of the sun.</summary>
    public Vector3 SunColor { get; init; }

    /// <summary>How strong the sun is.</summary>
    public float SunStrength { get; init; }

    /// <summary>The colour of the light from all sides.</summary>
    public Vector3 AmbientColor { get; init; }

    /// <summary>How strong the light from all sides is.</summary>
    public float AmbientStrength { get; init; }

    /// <summary>The colour of a plain background.</summary>
    public Vector3 BackgroundColor { get; init; }

    /// <summary>How bright the background is.</summary>
    public float BackgroundStrength { get; init; }

    /// <summary>The colour of the fog.</summary>
    public Vector3 FogColor { get; init; }

    /// <summary>How dense the fog is, or 0 for none. With <see cref="FogEnds"/> it is how much is hidden at the far end, and 1 for everything.</summary>
    public float FogDensity { get; init; }

    /// <summary>How many metres from the camera the fog begins and where it is thickest, or null for one that is the same everywhere.</summary>
    public (float Begin, float End)? FogEnds { get; init; }

    /// <summary>How bright the whole picture is.</summary>
    public float Exposure { get; init; }

    /// <summary>These values with those that a light has in their place.</summary>
    /// <param name="light">The light, or null for these as they are.</param>
    public LightValues With(Lighting? light) => With(light, light?.Sun?.From);

    internal LightValues With(Lighting? light, Vector3? sunFrom) => light is null ? this : new()
    {
        SunFrom = sunFrom is { } from ? Vector3.Normalize(from) : SunFrom,
        SunColor = light.Sun?.Color ?? SunColor,
        SunStrength = light.Sun?.Strength ?? SunStrength,
        AmbientColor = light.Ambient?.Color ?? AmbientColor,
        AmbientStrength = light.Ambient?.Strength ?? AmbientStrength,
        BackgroundColor = light.Background?.Color ?? BackgroundColor,
        BackgroundStrength = light.Background?.Strength ?? BackgroundStrength,
        FogColor = light.Fog?.Color ?? FogColor,
        FogDensity = light.Fog?.Density ?? (light.Fog?.End is null ? FogDensity : 1),
        FogEnds = light.Fog?.End is { } end ? (light.Fog.Begin ?? 0, end) : light.Fog?.Density is null ? FogEnds : null,
        Exposure = light.Exposure ?? Exposure,
    };

    /// <summary>These values on their way to others. The sun goes the shorter way.</summary>
    /// <param name="to">The others.</param>
    /// <param name="share">From 0 for these to 1 for the others.</param>
    public LightValues Toward(in LightValues to, float share) => share <= 0 ? this : share >= 1 ? to : MixFog(to, share) with
    {
        SunFrom = Turn(SunFrom, to.SunFrom, share),
        SunColor = Mix(SunColor, SunStrength, to.SunColor, to.SunStrength, share),
        SunStrength = float.Lerp(SunStrength, to.SunStrength, share),
        AmbientColor = Mix(AmbientColor, AmbientStrength, to.AmbientColor, to.AmbientStrength, share),
        AmbientStrength = float.Lerp(AmbientStrength, to.AmbientStrength, share),
        BackgroundColor = Mix(BackgroundColor, BackgroundStrength, to.BackgroundColor, to.BackgroundStrength, share),
        BackgroundStrength = float.Lerp(BackgroundStrength, to.BackgroundStrength, share),
        Exposure = float.Lerp(Exposure, to.Exposure, share),
    };

    // A picture has one kind of fog. So one with ends and one without do not mix: the first is gone in the middle, and then the other comes.
    private LightValues MixFog(in LightValues to, float share)
    {
        if (FogDensity > 0 && to.FogDensity > 0 && FogEnds is null != to.FogEnds is null)
        {
            return share < 0.5f ? new() { FogColor = FogColor, FogDensity = FogDensity * (1 - (2 * share)), FogEnds = FogEnds }
                : new() { FogColor = to.FogColor, FogDensity = to.FogDensity * ((2 * share) - 1), FogEnds = to.FogEnds };
        }
        return new()
        {
            FogColor = Mix(FogColor, FogDensity, to.FogColor, to.FogDensity, share),
            FogDensity = float.Lerp(FogDensity, to.FogDensity, share),
            FogEnds = FogDensity == 0 ? to.FogEnds : to.FogDensity == 0 ? FogEnds
                : FogEnds is { } ends && to.FogEnds is { } others ? (float.Lerp(ends.Begin, others.Begin, share), float.Lerp(ends.End, others.End, share)) : null,
        };
    }

    // What has no strength at one end has the colour of the other one all the way.
    private static Vector3 Mix(Vector3 from, float strength, Vector3 to, float toStrength, float share) =>
        strength == 0 ? to : toStrength == 0 ? from : Vector3.Lerp(from, to, share);

    private static Vector3 Turn(Vector3 from, Vector3 to, float share)
    {
        const float Tiny = 1e-6f;
        Vector3 axis = Vector3.Cross(from, to);
        float dot = Vector3.Dot(from, to);
        if (axis.LengthSquared() < Tiny)
        {
            if (dot >= 0)
            {
                return to;
            }
            // Opposite to each other, so any way is as short.
            axis = Vector3.Cross(from, MathF.Abs(from.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX);
        }
        float angle = MathF.Atan2(Vector3.Cross(from, to).Length(), dot);
        return Vector3.Normalize(Vector3.Transform(from, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), angle * share)));
    }
}
