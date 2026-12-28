// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Commands;

namespace Ore.Narrative.Scenes;

/// <summary>Who looks at what, see <see cref="SceneStep.Gaze"/>. It counts for whoever the scene holds at the moment.</summary>
public sealed record StepGaze : IStepAim
{
    /// <summary>Who looks: one role that the scene holds, or several.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public required IReadOnlyList<string> Who { get; init; }

    /// <summary>At whom or what, written as <see cref="SceneStep.Look"/> but for a shot, or between two names, bones or points. Their eyes go along with somebody who moves. Without it they let go.</summary>
    [JsonConverter(typeof(NameOrPointJsonConverter))]
    public string? At { get; init; }

    /// <summary>How much of the turn the chest takes, from 0 to 1 and as far as the body can, also during a clip or an action. Without it that is as the body says, and nothing during these.</summary>
    public float? Chest { get; init; }

    /// <summary>For how long, or null until the next gaze of the same person.</summary>
    public float? Seconds { get; init; }
}
