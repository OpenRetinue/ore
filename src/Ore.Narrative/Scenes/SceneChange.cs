// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <summary>What <see cref="SceneStep.Fade"/> and <see cref="SceneStep.Light"/> go over to.</summary>
public sealed record SceneChange
{
    /// <summary>In place of a colour: the picture without a fade.</summary>
    internal const string Picture = "picture";

    /// <summary>For a fade a colour, or <c>picture</c> for none. For the light the id of a <see cref="Lighting"/>, or <c>usual</c> for that without a scene.</summary>
    public required string To { get; init; }

    /// <summary>How long it takes. 0 is a cut.</summary>
    public required float Seconds { get; init; }

    /// <summary>Where it is slow.</summary>
    public Easing Easing { get; init; }
}

/// <summary>A fade of the picture that a scene has begun.</summary>
/// <param name="Scene">The scene at work.</param>
/// <param name="Color">The colour that lies over the picture at its end, with red, green and blue from 0 to 1, or null for none.</param>
/// <param name="Change">How it goes there.</param>
/// <param name="Since">The tick in which it began.</param>
public readonly record struct SceneFade(EntityId Scene, Vector3? Color, SceneChange Change, long Since);

/// <summary>A change of the light that a scene has begun.</summary>
/// <param name="Scene">The scene at work.</param>
/// <param name="Lighting">The light at its end, or null for the usual one.</param>
/// <param name="Change">How it goes there.</param>
/// <param name="Since">The tick in which it began.</param>
/// <param name="Returns">How the view goes back to the player once the scene is over, and the light with it, or null for a cut.</param>
public readonly record struct SceneLight(EntityId Scene, Lighting? Lighting, SceneChange Change, long Since, SceneFlight? Returns)
{
    /// <summary>The direction from which its sun shines, or null for that of the usual one.</summary>
    public Vector3? SunFrom { get; init; }
}
