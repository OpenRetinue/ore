// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Navigation.DotRecast;

/// <summary>For whom a navigation mesh is built, and how finely. Lengths are in metres.</summary>
public sealed record NavigationMeshSettings
{
    /// <summary>The radius of the largest walker. The mesh keeps this far from walls.</summary>
    public float AgentRadius { get; init; } = 0.4f;

    /// <summary>The height of the tallest walker.</summary>
    public float AgentHeight { get; init; } = 1.8f;

    /// <summary>The highest step that is walked up.</summary>
    public float MaxClimb { get; init; } = 0.4f;

    /// <summary>The steepest slope that is walked up, in radians.</summary>
    public float MaxSlopeRadians { get; init; } = MathF.PI / 4;

    /// <summary>
    /// The width of the cells that the ground is cut into. With 0.1 m, narrow doors and steep stairs have a way
    /// through. With 0.2 m a large open level is built three times as fast.
    /// </summary>
    /// <remarks>
    /// Walkers are sure of a way through an opening that is wider than twice their radius, rounded up to whole cells,
    /// and 2 cells more, or 3.5 cells more where its wall lies at an angle to the X and Z axes. With the default
    /// settings that is 1 m and 1.15 m. Whether there is a way through a narrower one depends on where it lies.
    /// </remarks>
    public float CellSize { get; init; } = 0.1f;

    /// <summary>The height of the cells that the ground is cut into, in metres.</summary>
    public float CellHeight { get; init; } = 0.05f;

    /// <summary>
    /// The width of a tile. Closing a box builds the tiles again that it touches. Smaller tiles are built faster and
    /// make long paths slower to find.
    /// </summary>
    public float TileSize { get; init; } = 8;

    internal void ThrowIfInvalid()
    {
        foreach (float length in new[] { AgentRadius, AgentHeight, MaxClimb, CellSize, CellHeight, TileSize })
        {
            if (!float.IsFinite(length) || length <= 0)
            {
                throw new ArgumentException($"The lengths of a navigation mesh are finite and above zero: {this}.");
            }
        }
        if (MaxSlopeRadians is not (>= 0 and < MathF.PI / 2))
        {
            throw new ArgumentException($"The steepest slope lies between level and upright: {this}.");
        }
    }
}
