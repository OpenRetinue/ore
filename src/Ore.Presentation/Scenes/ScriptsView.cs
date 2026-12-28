// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Narrative.Scenes;
using Ore.Presentation.Bodies;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>Works out which scripts of the game are on whom in scenes, and lets those go softly whose scene is over or has let go of the person. It draws nothing and needs no host.</summary>
/// <remarks>While a scene is at work, its scripts follow from the state of the world alone, so they are the same after a load.</remarks>
/// <param name="scenes">The scenes of the game.</param>
/// <param name="find">Gives where a place or a bone is in the picture, or null if it is not there. For a place between two it is asked for each.</param>
public sealed class ScriptsView(ScenesView scenes, Func<BodyTarget, Vector3?> find)
{
    private readonly Steps _steps = new(scenes);
    private readonly List<SeenScript> _seen = [];
    private readonly List<RunningScript> _running = [];

    /// <summary>Ends all scripts at once, for another world.</summary>
    public void Clear()
    {
        _steps.Clear();
        foreach (RunningScript script in _running)
        {
            script.End();
        }
        _running.Clear();
    }

    /// <summary>Finds the scripts that there are now. Call it once for each picture, after what the places hang on is placed.</summary>
    /// <param name="world">The world.</param>
    /// <param name="found">Gets them in place of what it has. One that is gone from it has <see cref="RunningScript.HasEnded"/>.</param>
    /// <param name="seconds">Since the last call.</param>
    /// <param name="fraction">How far the picture is on its way from the step before the last to the last one, as for bodies.</param>
    public void Follow(WorldView world, List<RunningScript> found, float seconds, float fraction = 1)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        _steps.Follow(world, _seen, seconds, fraction);
        for (int index = _running.Count - 1; index >= 0; index--)
        {
            if (FindSeen(_running[index]) is not { } seen)
            {
                _running[index].End();
                _running.RemoveAt(index);
                continue;
            }
            _running[index].Follow(world, seen, _steps.Told, scenes, find);
        }
        foreach (SeenScript seen in _seen)
        {
            if (!seen.IsOver && !IsRunning(seen))
            {
                RunningScript script = new(seen);
                script.Follow(world, seen, _steps.Told, scenes, find);
                _running.Add(script);
            }
        }
        found.Clear();
        found.AddRange(_running);
    }

    private SeenScript? FindSeen(RunningScript script)
    {
        foreach (SeenScript seen in _seen)
        {
            if (!seen.IsOver && seen.IsSameAs(script))
            {
                return seen;
            }
        }
        return null;
    }

    private bool IsRunning(in SeenScript seen)
    {
        foreach (RunningScript script in _running)
        {
            if (seen.IsSameAs(script))
            {
                return true;
            }
        }
        return false;
    }

    private sealed class Steps(ScenesView scenes) : FollowedSteps<SceneScript, SeenScript>
    {
        private float _fraction;

        public IReadOnlyList<SceneScript> Told => Found;

        protected override void Find(WorldView world, float fraction, List<SceneScript> found)
        {
            _fraction = fraction;
            scenes.FindScripts(world, found);
        }

        protected override bool AreSame(in SceneScript one, in SceneScript other) => one.Scene == other.Scene && one.Who == other.Who && one.Script.Name == other.Script.Name;

        protected override bool AreSame(in SeenScript one, in SeenScript other) => one.Scene == other.Scene && one.Who == other.Who && one.Began == other.Began && one.Name == other.Name;

        protected override (long Since, float Seconds) TimesOf(in SceneScript step) => (step.Since, step.Script.Seconds);

        protected override bool HasRest(in SeenScript seen)
        {
            // One that a step has ended was as far gone as the step says.
            for (int index = 0; index < Found.Count; index++)
            {
                if (Found[index].Scene == seen.Scene && Found[index].Who == seen.Who && Found[index].Script.Name == seen.Name)
                {
                    return false;
                }
            }
            return seen.Weight > 0;
        }

        protected override SeenScript Rest(in SeenScript seen, float share) => seen with { Weight = seen.Weight * (1 - share), Seconds = seen.Seconds + (share * RestSeconds) };

        protected override SeenScript? Go(WorldView world, in SeenScript? from, in SceneScript step, float share)
        {
            // The first that is told may go on from one that is forgotten.
            float before = from?.Weight ?? (step.Since > step.Began ? step.Script.Weight : 0);
            return new(step.Scene, step.Who, step.Script.Name, step.Began, float.Lerp(before, step.Script.Weight, share), ScenesView.SecondsSince(world, step.Began, _fraction))
            {
                IsOver = share >= 1 && step.Script.Weight == 0,
            };
        }
    }
}

/// <summary>A script as it is in a picture.</summary>
internal readonly record struct SeenScript(EntityId Scene, EntityId Who, string Name, long Began, float Weight, float Seconds)
{
    /// <summary>Whether a step has taken its weight to 0.</summary>
    public bool IsOver { get; init; }

    public bool IsSameAs(RunningScript script) => Scene == script.Scene && Who == script.Who && Began == script.Began && Name == script.Name;

    public bool IsOf(in SceneScript step) => Scene == step.Scene && Who == step.Who && Began == step.Began && Name == step.Script.Name;
}
