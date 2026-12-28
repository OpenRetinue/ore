// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Narrative.Scenes;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>Works out how loud scenes let whole kinds of sounds be, and lets that go back softly once a scene is over.</summary>
/// <remarks>While a scene is at work, its levels follow from the state of the world alone, so they are the same after a load.</remarks>
/// <param name="scenes">The scenes of the game.</param>
public sealed class AudioLevelsView(ScenesView scenes)
{
    private readonly Steps _steps = new(scenes);
    private readonly List<(EntityId Scene, string Kind, float Volume)> _found = [];

    /// <summary>Begins with all of each volume, for another world.</summary>
    public void Clear()
    {
        _steps.Clear();
        _found.Clear();
    }

    /// <summary>Finds the levels that count now. Call it once for each picture.</summary>
    /// <param name="world">The world.</param>
    /// <param name="seconds">Since the last call.</param>
    /// <param name="fraction">How far the picture is on its way from the step before the last to the last one, as for bodies.</param>
    public void Follow(WorldView world, float seconds, float fraction = 1)
    {
        ArgumentNullException.ThrowIfNull(world);
        _steps.Follow(world, _found, seconds, fraction);
    }

    /// <summary>The share of the volume of a kind that is left, from 0 to 1. Of several scenes the lowest counts.</summary>
    public float GetLevel(string kind)
    {
        float lowest = 1;
        foreach ((_, string one, float volume) in _found)
        {
            lowest = one == kind ? Math.Min(lowest, volume) : lowest;
        }
        return lowest;
    }

    private sealed class Steps(ScenesView scenes) : FollowedSteps<SceneAudioLevel, (EntityId Scene, string Kind, float Volume)>
    {
        protected override void Find(WorldView world, float fraction, List<SceneAudioLevel> found) => scenes.FindAudioLevels(world, found);

        protected override bool AreSame(in SceneAudioLevel one, in SceneAudioLevel other) => one.Scene == other.Scene && one.Kind == other.Kind;

        protected override bool AreSame(in (EntityId Scene, string Kind, float Volume) one, in (EntityId Scene, string Kind, float Volume) other) =>
            one.Scene == other.Scene && one.Kind == other.Kind;

        protected override (long Since, float Seconds) TimesOf(in SceneAudioLevel step) => (step.Since, step.Level.Seconds);

        protected override bool HasRest(in (EntityId Scene, string Kind, float Volume) seen) => seen.Volume < 1;

        protected override (EntityId Scene, string Kind, float Volume) Rest(in (EntityId Scene, string Kind, float Volume) seen, float share) =>
            seen with { Volume = float.Lerp(seen.Volume, 1, share) };

        protected override (EntityId Scene, string Kind, float Volume)? Go(WorldView world, in (EntityId Scene, string Kind, float Volume)? from, in SceneAudioLevel step, float share) =>
            (step.Scene, step.Kind, float.Lerp(from?.Volume ?? 1, step.Level.Volume, share));
    }
}
