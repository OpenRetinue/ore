// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;

namespace Ore.Narrative.Scenes;

/// <content>The sounds with a name that scenes have in the world, and the levels of kinds of sounds.</content>
public sealed partial class LevelScenes
{
    /// <summary>What the scenes of the content call the sounds to which they give a name, each once.</summary>
    public IReadOnlyCollection<string> SoundNames => [.. _plans.Value.Values.SelectMany(static plan => plan.Showing).Select(static step => step.Step.Audio?.Sound).OfType<string>().Distinct()];

    /// <summary>How many sounds with a name one scene of the content can have at once.</summary>
    /// <param name="withPlace">Whether those at a place are meant, or those from nowhere.</param>
    public int CountMostSounds(bool withPlace) => _plans.Value.Values.Select(plan => plan.Showing.Select(static step => step.Step.Audio).OfType<StepAudio>()
        .Where(audio => audio.Sound is not null && audio.At is not null == withPlace).DistinctBy(static audio => (audio.Name, audio.Sound)).Count()).DefaultIfEmpty().Max();

    /// <summary>Finds the sounds with a name of all scenes at work. Of those of one scene with one name the last is what counts now, and before it are those from which it still goes there.</summary>
    /// <param name="world">The world.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public void FindAudio(WorldView world, List<SceneAudio> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        FindShown(world, SceneChannel.Audio, found, static (all, run, step, at, shown) => all.Add(new(run, step.Audio!, at, shown.Since, shown.Began)));
    }

    /// <summary>The kinds of sounds whose level a scene of the content changes, each once.</summary>
    public IReadOnlyCollection<string> KindsWithLevel => [.. _plans.Value.Values.SelectMany(static plan => plan.Showing).SelectMany(static step => step.Step.AudioLevel?.Of ?? []).Distinct()];

    /// <summary>Finds the levels of kinds of sounds of all scenes at work, one for each kind of a step. Of those of one scene and kind the last is what counts now, and before it are those from which
    /// it still goes there.</summary>
    /// <param name="world">The world.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public void FindAudioLevels(WorldView world, List<SceneAudioLevel> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        FindShown(world, SceneChannel.AudioLevel, found, static (all, run, step, _, shown) =>
        {
            for (int index = 0; index < step.AudioLevel!.Of.Count; index++)
            {
                all.Add(new(run, step.AudioLevel.Of[index], step.AudioLevel, shown.Since));
            }
        });
    }
}
