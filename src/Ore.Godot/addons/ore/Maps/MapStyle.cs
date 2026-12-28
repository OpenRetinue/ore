// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;

namespace Ore.Godot;

/// <summary>How a <see cref="MapView"/> draws the ground.</summary>
public sealed record MapStyle
{
    /// <summary>Whether the ground is drawn that can be walked. Without it only the pictures are.</summary>
    public bool ShowsGround { get; init; } = true;

    /// <summary>The colour of the ground. It may be half transparent.</summary>
    public Color Ground { get; init; } = new(0.55f, 0.5f, 0.42f);

    /// <summary>The colour of the line at which the ground ends.</summary>
    public Color Border { get; init; } = new(0.2f, 0.17f, 0.13f);

    /// <summary>How wide that line is, in pixels at any zoom.</summary>
    public float BorderPixels { get; init; } = 2;

    /// <summary>How much of unexplored ground is seen, from 0 to 1. At 1 the map shows everything, such as in a game without exploration.</summary>
    public float UnexploredOpacity { get; init; }

    /// <summary>A shader in place of that of ORE, <c>addons/ore/Maps/map.gdshader</c>, with the uniforms of that one.</summary>
    public Shader? Shader { get; init; }
}
