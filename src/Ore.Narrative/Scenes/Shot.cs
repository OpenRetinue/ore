// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;

namespace Ore.Narrative.Scenes;

/// <summary>A place from where scenes show something, such as the view from a door. It is no thing of the world, so it is there in every region.</summary>
public sealed record Shot : IDefinition
{
    /// <summary>The name by which <see cref="SceneStep.Look"/> and <see cref="SceneFlight.Through"/> call it. No role and no thing of a level has it.</summary>
    public required DefinitionId Id { get; init; }

    /// <summary>Where the camera is.</summary>
    public required Vector3 From { get; init; }

    /// <summary>The point it looks at.</summary>
    public required Vector3 Look { get; init; }

    /// <summary>How wide it sees from side to side, in degrees, or null for as wide as the camera of the player.</summary>
    public float? FieldOfView { get; init; }

    /// <summary>By how many degrees the camera leans around its line of sight: above 0 to its right, which turns the picture to the left.</summary>
    public float Roll { get; init; }

    /// <summary>What is sharp, or null for everything. A name in it is one of the scene that shows the shot. It does not count where a flight only passes the shot.</summary>
    public SceneFocus? Focus { get; init; }
}
