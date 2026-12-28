// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Ore.Narrative.Scenes;
using Ore.Presentation.Bodies;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>A script of the game that is on somebody now, see <see cref="StepScript"/>. It is the same object from picture to picture until it is over.</summary>
public sealed class RunningScript
{
    private readonly List<RunningScriptStep> _steps = [];
    private readonly List<FoundPlace> _places = [];
    private (long Since, int Step)? _last;

    internal RunningScript(in SeenScript seen) => (Scene, Who, Name, Began) = (seen.Scene, seen.Who, seen.Name, seen.Began);

    /// <summary>The scene that has it there.</summary>
    public EntityId Scene { get; }

    /// <summary>On whom it is.</summary>
    public EntityId Who { get; }

    /// <summary>What the game calls it.</summary>
    public string Name { get; }

    /// <summary>For how long it has been there, in the time of the world and as far as the picture has come between two steps of it. It never goes back, and stands still while the world does.</summary>
    public float Seconds { get; private set; }

    /// <summary>How much of what it does is seen, from 0 to 1.</summary>
    public float Weight { get; private set; }

    /// <summary>Whether it is over. A step has taken its weight to 0, or its scene is over or has let go of the person, and it has gone softly since.</summary>
    public bool HasEnded { get; private set; }

    /// <summary>What it was told so far, the oldest first, and at most the last <see cref="StepScript.MostStepsKept"/>. After a load it has those from before too.</summary>
    public IReadOnlyList<RunningScriptStep> Steps => _steps;

    /// <summary>The tick in which it began.</summary>
    internal long Began { get; }

    /// <summary>Finds a place of the last step that names it, in world space and as it is in this picture, or null if no step does or it is gone.</summary>
    public Vector3? FindPlace(string name)
    {
        foreach (FoundPlace place in _places)
        {
            if (place.Name == name)
            {
                return place.Point;
            }
        }
        return null;
    }

    internal void Follow(WorldView world, in SeenScript seen, IReadOnlyList<SceneScript> told, ScenesView scenes, Func<BodyTarget, Vector3?> find)
    {
        (Seconds, Weight) = (seen.Seconds, seen.Weight);
        (long, int)? last = _last;
        bool isNew = last is null;
        bool isTold = false;
        for (int index = 0; index < told.Count; index++)
        {
            SceneScript step = told[index];
            if (!seen.IsOf(step))
            {
                continue;
            }
            isTold = true;
            if (isNew)
            {
                Add(step, world.TicksPerSecond);
            }
            isNew |= (step.Since, step.Step) == last;
        }
        foreach (ref FoundPlace place in CollectionsMarshal.AsSpan(_places))
        {
            // One of a moment stays where it was. Once the scene is over, the others go on from what they were last.
            if (isTold && place.At.Point is null)
            {
                place.At = scenes.FindPlace(world, place.Step, place.Name);
            }
            place.Point = SceneTargets.FindPoint(world, place.At, find);
        }
    }

    internal void End() => (Weight, HasEnded) = (0, true);

    private void Add(in SceneScript step, int ticksPerSecond)
    {
        _last = (step.Since, step.Step);
        if (_steps.Count == StepScript.MostStepsKept)
        {
            _steps.RemoveAt(0);
        }
        _steps.Add(new(this, _steps.Count == 0 ? 0 : _steps[^1].Number + 1, step.Script, (float)(step.Since - Began) / ticksPerSecond));
        foreach (string name in step.Script.Places.Keys)
        {
            _places.RemoveAll(place => place.Name == name);
            _places.Add(new() { Name = name, Step = step });
        }
    }

    private struct FoundPlace
    {
        public string Name { get; init; }

        public SceneScript Step { get; init; }

        public CameraPlace At { get; set; }

        public Vector3? Point { get; set; }
    }
}

/// <summary>What a step has told a script.</summary>
public sealed class RunningScriptStep
{
    private readonly RunningScript _script;
    private readonly StepScript _said;
    private readonly float _at;

    internal RunningScriptStep(RunningScript script, int number, StepScript said, float at) => (_script, Number, _said, _at) = (script, number, said, at);

    /// <summary>Counts the steps that this <see cref="RunningScript"/> was told, from 0.</summary>
    public int Number { get; }

    /// <summary>How long ago the step began, in the time of <see cref="RunningScript.Seconds"/>.</summary>
    public float SecondsAgo => Math.Max(0, _script.Seconds - _at);

    /// <summary>How long the weight takes to get to <see cref="Weight"/>.</summary>
    public float Seconds => _said.Seconds;

    /// <summary>The weight at the end of it.</summary>
    public float Weight => _said.Weight;

    /// <summary>What content says, as it is written there.</summary>
    public IReadOnlyDictionary<string, JsonElement> Parameters => _said.Parameters;
}
