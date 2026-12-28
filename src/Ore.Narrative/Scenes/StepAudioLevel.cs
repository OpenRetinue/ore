// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <summary>How loud a scene lets whole kinds of sounds be, see <see cref="SceneStep.AudioLevel"/>.</summary>
public sealed record StepAudioLevel
{
    /// <summary>Which kinds, such as the music: one or several. The game says what they are.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public required IReadOnlyList<string> Of { get; init; }

    /// <summary>The share of their volume that is left, from 0 to 1. Without it all of it is back.</summary>
    public float Volume { get; init; } = 1;

    /// <summary>How long it takes to be so. 0 is at once.</summary>
    public float Seconds { get; init; }

    internal IEnumerable<string> FindFaults()
    {
        if (Of.Count == 0 || Of.Contains(""))
        {
            yield return "'of' names a kind or several.";
        }
        if (!(Volume is >= 0 and <= 1 && Seconds >= 0 && float.IsFinite(Seconds)))
        {
            yield return "'volume' is from 0 to 1, and 'seconds' is 0 or more.";
        }
    }
}

/// <summary>What a scene has begun with the level of a kind of sounds.</summary>
/// <param name="Scene">The scene at work.</param>
/// <param name="Kind">Which kind.</param>
/// <param name="Level">How it is at the end of it.</param>
/// <param name="Since">The tick in which it began.</param>
public readonly record struct SceneAudioLevel(EntityId Scene, string Kind, StepAudioLevel Level, long Since);
