// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes;

/// <summary>A sound with a name that a scene has in the world, see <see cref="SceneStep.Audio"/>.</summary>
public sealed record StepAudio
{
    /// <summary>Which one of the scene. A later step with this name changes it, and says all of it anew.</summary>
    public required string Name { get; init; }

    /// <summary>What it is called where sounds are played. Without it the sound fades out.</summary>
    public string? Sound { get; init; }

    /// <summary>Where it is, written as <see cref="StepGaze.At"/>. It goes along with what moves. Without it the sound comes from nowhere.</summary>
    [JsonConverter(typeof(NameOrPointJsonConverter))]
    public string? At { get; init; }

    /// <summary>How loud it is, as a factor beside what the game says of the sound.</summary>
    public float Volume { get; init; } = 1;

    /// <summary>How high and fast it is, as a factor of the same kind. 2 is an octave higher.</summary>
    public float Pitch { get; init; } = 1;

    /// <summary>How long it takes to be so. 0 is at once.</summary>
    public float Seconds { get; init; }

    /// <summary>Whether a sound goes on when this step follows one with its name. Another sound, or one that gets or loses its place, begins anew.</summary>
    internal bool GoesOnFrom(StepAudio before) => Sound == before.Sound && At is null == before.At is null;

    internal IEnumerable<string> FindFaults()
    {
        if (Name.Length == 0 || Sound?.Length == 0)
        {
            yield return "'name' and 'sound' are not empty.";
        }
        if (!(Volume >= 0 && float.IsFinite(Volume) && Pitch > 0 && float.IsFinite(Pitch) && Seconds >= 0 && float.IsFinite(Seconds)))
        {
            yield return "'volume' and 'seconds' are 0 or more, and 'pitch' is above 0.";
        }
        if (Sound is null && this != new StepAudio { Name = Name, Seconds = Seconds })
        {
            yield return "Without 'sound' it fades out, and has only 'name' and 'seconds'.";
        }
    }
}

/// <summary>What a scene has begun with a sound.</summary>
/// <param name="Scene">The scene at work.</param>
/// <param name="Audio">How it is at the end of it.</param>
/// <param name="At">Where it is then, and nowhere if it has no place or what carries it is gone.</param>
/// <param name="Since">The tick in which it began.</param>
/// <param name="Began">The tick in which the sound itself began.</param>
public readonly record struct SceneAudio(EntityId Scene, StepAudio Audio, CameraPlace At, long Since, long Began);
