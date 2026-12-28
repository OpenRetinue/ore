// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Presentation.Cameras;

/// <summary>The limits of an <see cref="OrbitCamera"/> and how softly it moves. Lengths are in metres and angles in radians.</summary>
public sealed record OrbitCameraSettings
{
    /// <summary>The least distance from the point of interest, above 0.</summary>
    public required float MinDistance { get; init; }

    /// <summary>The greatest distance from the point of interest.</summary>
    public required float MaxDistance { get; init; }

    /// <summary>The least tilt, as <see cref="CameraPose.Tilt"/>. Below 0 it looks up.</summary>
    public required float MinTilt { get; init; }

    /// <summary>The greatest tilt, up to a quarter turn.</summary>
    public required float MaxTilt { get; init; }

    /// <summary>
    /// How many seconds it is behind a point of interest that moves evenly. To another one that stands, it has gone 95% of the way
    /// after 2.4 times as long, however far that is. With 0 it is there at once.
    /// </summary>
    public float FocusLag { get; init; } = 0.15f;

    /// <summary>The same for turning and tilting.</summary>
    public float TurnLag { get; init; } = 0.05f;

    /// <summary>The same for the distance.</summary>
    public float ZoomLag { get; init; } = 0.1f;

    /// <summary>If the point of interest is farther from the last one than this, the camera is there at once.</summary>
    public float CutDistance { get; init; } = float.PositiveInfinity;

    internal void Check()
    {
        if (!(MinDistance > 0 && MaxDistance >= MinDistance && float.IsFinite(MaxDistance)))
        {
            throw new ArgumentException($"There is no distance from {MinDistance} to {MaxDistance} m.");
        }
        if (!(MinTilt >= -MathF.PI / 2 && MaxTilt >= MinTilt && MaxTilt <= MathF.PI / 2))
        {
            throw new ArgumentException($"There is no tilt from {MinTilt} to {MaxTilt}.");
        }
        if (!(FocusLag >= 0 && TurnLag >= 0 && ZoomLag >= 0 && float.IsFinite(FocusLag + TurnLag + ZoomLag) && CutDistance >= 0))
        {
            throw new ArgumentException("The lags are finite, and they and the distance for a cut are not negative.");
        }
    }
}
