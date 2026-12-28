// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using Godot;

namespace Ore.Godot;

/// <summary>What a game plays for a sound of a scene. The volume and the pitch that the scene says are multiplied with those here.</summary>
/// <param name="Stream">What is played. It should be loaded already.</param>
public sealed record SceneSound(AudioStream Stream)
{
    /// <summary>The bus over which it goes.</summary>
    public StringName Bus { get; init; } = "Master";

    /// <summary>How loud it is, as a factor.</summary>
    public float Volume { get; init; } = 1;

    /// <summary>How high and fast it is, as a factor.</summary>
    public float Pitch { get; init; } = 1;

    /// <summary>How it falls off with the distance. This and what follows count only for a sound that has a place.</summary>
    public AudioStreamPlayer3D.AttenuationModelEnum AttenuationModel { get; init; } = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance;

    /// <summary>As <see cref="AudioStreamPlayer3D.UnitSize"/>.</summary>
    public float UnitSize { get; init; } = 10;

    /// <summary>From how many metres on it is not heard, or 0 for no such limit.</summary>
    public float MaxDistance { get; init; }

    /// <summary>Whether it goes on until the scene ends it. The stream should loop too: one that does not is played again each time it ends, with a small gap.</summary>
    public bool Loops { get; init; }
}
