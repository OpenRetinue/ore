// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.Commands;

namespace Ore.Narrative.Scenes;

/// <summary>What a camera has in focus, and how soft the rest of the picture is.</summary>
public sealed record SceneFocus
{
    /// <summary>Whom or what it is on, also while they move, written as <see cref="SceneStep.Look"/> but for a shot and for a place that is found once. Without it there is <see cref="Meters"/>.</summary>
    [JsonConverter(typeof(NameOrPointJsonConverter))]
    public string? On { get; init; }

    /// <summary>How far from the camera it is, along its line of sight, above 0.</summary>
    public float? Meters { get; init; }

    /// <summary>How soft what lies far behind the focus is, from 0 for sharp to 1.</summary>
    public float Blur { get; init; } = 0.5f;
}
