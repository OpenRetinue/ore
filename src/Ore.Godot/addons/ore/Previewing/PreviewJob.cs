// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>What a <see cref="ScenePreview"/> does with its scene from one second to another, and what comes of it. It ends itself with <see cref="ScenePreview.Finish"/>.</summary>
internal abstract class PreviewJob(ScenePreview preview, PreviewArguments arguments, PlayedScene scene) : IDisposable
{
    // Of the scene. One that takes longer without a second to stop at has no end.
    protected const double MostSeconds = 600;

    private readonly List<(EntityId Who, Vector3 At)> _steps = [];
    private StreamWriter? _list;
    private bool _hasLetGo;
    private SceneEventLog? _events;

    protected ScenePreview Preview { get; } = preview;

    protected PreviewArguments Arguments { get; } = arguments;

    protected PlayedScene Scene { get; } = scene;

    protected virtual double? SecondOfFilm => null;

    /// <summary>The first and the last second that were shown, or null for none.</summary>
    public (double First, double Last)? Shown { get; private set; }

    /// <summary>How many pictures it has made.</summary>
    public virtual int Pictures => 0;

    /// <summary>The scripts that were shown and had begun later than in a run from the beginning.</summary>
    public SortedSet<string> LateScripts { get; } = new(StringComparer.Ordinal);

    /// <summary>What it has made, for the last line.</summary>
    public virtual string Made => _events is not null ? $", {_events.Count} events" : "";

    public static PreviewJob Make(ScenePreview preview, PreviewArguments arguments, PlayedScene scene) =>
        arguments.Mode switch
        {
            PreviewMode.Look or PreviewMode.Picture => new LookJob(preview, arguments, scene),
            PreviewMode.Stand => new StandJob(preview, arguments, scene),
            _ => new PlayJob(preview, arguments, scene),
        };

    public virtual void Begin()
    {
        (Scene.HasOneStepPerFrame, Scene.HasOneFramePerStep) = (false, false);
        if (Preview.IsByHand)
        {
            Scene.GoOnInTick();
        }
        else
        {
            Scene.GoOn();
        }
        if (Arguments.FindListPath() is { } list)
        {
            _list = new StreamWriter(ScenePreview.Locate(list));
            _events = new SceneEventLog(_list, FindSecondToList, () => SecondOfFilm, Scene.NameOf) { Scenes = Scene.Options.Scenes };
            _events.Attach(Scene.World);
            Scene.Followed += _events.Follow;
        }
    }

    /// <summary>Call it in each frame.</summary>
    /// <param name="secondsOfFrame">How long the frame lasts for the player.</param>
    public virtual void Update(double secondsOfFrame) => ListSteps();

    /// <summary>The command that cuts the film, or null.</summary>
    public virtual string? FindCut() => null;

    /// <summary>Writes what is still to be written after the end, which may take some frames.</summary>
    /// <param name="path">The file.</param>
    /// <param name="whenSaved">Gets whether there is a file.</param>
    public virtual void Save(string path, Action<bool> whenSaved) => whenSaved(false);

    public virtual void Dispose() => Stop();

    /// <summary>Lets go of the scene. What it has made can still be saved.</summary>
    public void Stop()
    {
        if (!_hasLetGo)
        {
            _hasLetGo = true;
            LetGo();
        }
    }

    protected virtual void LetGo()
    {
        Scene.WatchedShare = 1;
        if (_events is not null)
        {
            Scene.Followed -= _events.Follow;
        }
        _events?.Dispose();
        _list?.Dispose();
    }

    protected void NoteShown()
    {
        Shown = (Shown?.First ?? Scene.Seconds!.Value, Scene.Seconds!.Value);
        Scene.FindLateScripts(LateScripts);
    }

    // What the scene itself says of its end.
    protected void TellEnd()
    {
        if (Scene.Playback.Fault is { } fault)
        {
            Preview.Fail(fault);
        }
        else if (Preview.IsByHand)
        {
            // Who jumps beyond the end stands there.
            return;
        }
        else if (!Scene.Playback.IsOver && Arguments is { To: null, Seconds: null })
        {
            Preview.Fail(ScenePreview.Format($"it has no end within {MostSeconds} s, so give --to"));
        }
        else if (Math.Max(Arguments.From, Arguments.To ?? 0) is var last && !Scene.HasCome(last))
        {
            Preview.Fail(ScenePreview.Format($"it ends before second {last:0.##}"));
        }
    }

    private void ListSteps()
    {
        if (_hasLetGo || _events is null || Scene.Options.Models is not { } models)
        {
            return;
        }
        models.FindSteps(_steps);
        foreach ((EntityId who, Vector3 at) in _steps)
        {
            if (!Scene.Options.Host.IsFastForwarding)
            {
                _events.Write("step", who, at: at.ToNumerics());
            }
        }
    }

    private double? FindSecondToList() =>
        Scene.Seconds is { } second && Scene.HasCome(Arguments.From) && !(second > Arguments.To) ? second : null;
}
