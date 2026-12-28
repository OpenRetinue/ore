// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Narrative.Scenes;
using Ore.Presentation.Bodies;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>A sound with a name of a scene as it is heard now.</summary>
/// <param name="Scene">The scene at work. Another one can have a sound of the same name.</param>
/// <param name="Name">Its name in the scene.</param>
/// <param name="Began">The tick in which it began. One with another tick or another <paramref name="Sound"/> is played from its beginning.</param>
/// <param name="Sound">What the game plays.</param>
/// <param name="Position">Where it is, in world space, or null for nowhere.</param>
/// <param name="Volume">How loud it is, as a factor.</param>
/// <param name="Pitch">How high and fast it is, as a factor.</param>
/// <param name="Seconds">For how long it has lasted in the time of the world, for a player that begins later, such as after a load.</param>
public readonly record struct HeardSound(EntityId Scene, string Name, long Began, string Sound, Vector3? Position, float Volume, float Pitch, float Seconds)
{
    /// <summary>Whether this is the other one at another time.</summary>
    public bool IsSameAs(in HeardSound other) => Scene == other.Scene && Began == other.Began && Name == other.Name && Sound == other.Sound;
}

/// <summary>Works out the sounds with a name of scenes that are heard, and lets those fade whose scene is over or whose bearer is gone.</summary>
/// <remarks>While a scene is at work, its sounds follow from the state of the world alone, so they are the same after a load. It does not know how long a sound is, and gives one that has
/// ended by itself until the scene lets go of it.</remarks>
/// <param name="scenes">The scenes of the game.</param>
/// <param name="find">Gives where a place or a bone is in the picture, or null if it is not there. For a sound between two it is asked for each.</param>
public sealed class SoundsView(ScenesView scenes, Func<BodyTarget, Vector3?> find)
{
    private readonly Steps _steps = new(scenes, find);

    /// <summary>Begins without a sound, for another world.</summary>
    public void Clear() => _steps.Clear();

    /// <summary>Finds the sounds that are heard now. Call it once for each picture.</summary>
    /// <param name="world">The world.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    /// <param name="seconds">Since the last call.</param>
    /// <param name="fraction">How far the picture is on its way from the step before the last to the last one, as for bodies.</param>
    public void Follow(WorldView world, List<HeardSound> found, float seconds, float fraction = 1)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        _steps.Follow(world, found, seconds, fraction);
    }

    private sealed class Steps(ScenesView scenes, Func<BodyTarget, Vector3?> find) : FollowedSteps<SceneAudio, HeardSound>
    {
        private float _fraction;

        protected override void Find(WorldView world, float fraction, List<SceneAudio> found)
        {
            _fraction = fraction;
            scenes.FindAudio(world, found);
        }

        protected override bool AreSame(in SceneAudio one, in SceneAudio other) => one.Scene == other.Scene && one.Audio.Name == other.Audio.Name;

        protected override bool AreSame(in HeardSound one, in HeardSound other) => one.IsSameAs(other);

        protected override (long Since, float Seconds) TimesOf(in SceneAudio step) => (step.Since, step.Audio.Seconds);

        // One that a step has ended was as silent as the step says.
        protected override bool HasRest(in HeardSound seen)
        {
            for (int index = 0; index < Found.Count; index++)
            {
                if (Found[index].Scene == seen.Scene && Found[index].Audio is { Sound: null } ended && ended.Name == seen.Name)
                {
                    return false;
                }
            }
            return seen.Volume > 0;
        }

        protected override HeardSound Rest(in HeardSound seen, float share) => seen with { Volume = seen.Volume * (1 - share) };

        protected override HeardSound? Go(WorldView world, in HeardSound? from, in SceneAudio step, float share)
        {
            StepAudio audio = step.Audio;
            if (audio.Sound is not { } sound)
            {
                return from is { } fades && share < 1 ? fades with { Volume = fades.Volume * (1 - share) } : null;
            }
            Vector3? position = audio.At is null ? null : SceneTargets.FindPoint(world, step.At, find);
            if (audio.At is not null && position is null)
            {
                return null;
            }
            HeardSound to = new(step.Scene, audio.Name, step.Began, sound, position, audio.Volume, audio.Pitch, ScenesView.SecondsSince(world, step.Began, _fraction));
            return from is not { } before ? to with { Volume = to.Volume * share } : to with
            {
                Position = position is { } there && before.Position is { } here ? Vector3.Lerp(here, there, share) : position,
                Volume = float.Lerp(before.Volume, to.Volume, share),
                Pitch = float.Lerp(before.Pitch, to.Pitch, share),
            };
        }
    }
}
