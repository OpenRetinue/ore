// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>The scene of a <see cref="ScenePreview"/> in the world that the game shows, for one <see cref="PreviewJob"/> or for several one after the other.</summary>
internal sealed class PlayedScene : IDisposable
{
    private static readonly TimeSpan BudgetWhileSeen = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan BudgetWhileUnseen = TimeSpan.FromHours(1);

    private readonly ScriptsView? _scripts;
    private readonly List<RunningScript> _running = [];
    private readonly HashSet<RunningScript> _late = [];
    private double? _stopsAt;
    private bool _standsWhenReady;
    private bool _isLastStepToFollow;
    private bool _isSkipping;
    private bool _goesOnInTick;
    private int? _mostFramesBefore;

    /// <param name="options">What the game gave.</param>
    /// <param name="world">The world of the playback.</param>
    /// <param name="playback">Has begun in that world.</param>
    public PlayedScene(ScenePreviewOptions options, World world, ScenePlayback playback)
    {
        (Options, World, Playback) = (options, world, playback);
        _scripts = options.Scenes.HasScripts ? new ScriptsView(options.Scenes, static _ => null) : null;
        options.Host.Stepped += Follow;
        options.Host.WorldShown += Lose;
    }

    /// <summary>Told after each step, once the playback has followed it.</summary>
    public event Action<World>? Followed;

    /// <summary>Told when the game shows another world.</summary>
    public event Action? Lost;

    public ScenePreviewOptions Options { get; }

    public World World { get; }

    public ScenePlayback Playback { get; }

    public double? Seconds => Playback.Seconds;

    /// <summary>Whether the world still goes on and is the one that the game shows.</summary>
    public bool IsAlive => GodotObject.IsInstanceValid(Options.Host) && !Options.Host.IsQueuedForDeletion() && Options.Host.World == World && !World.HasFaulted;

    /// <summary>Whether it stands still, in a pause of the tree.</summary>
    public bool IsStanding { get; private set; }

    /// <summary>Whether the game itself had paused the tree when it stood still.</summary>
    public bool WasPaused { get; private set; }

    /// <summary>How fast it is watched, as a share of its own speed. What happens in it is the same.</summary>
    public double WatchedShare
    {
        set
        {
            if (GodotObject.IsInstanceValid(Options.Host))
            {
                Options.Host.WatchedShare = value;
            }
        }
    }

    /// <summary>See <see cref="WorldHost.HasOneStepPerFrame"/>.</summary>
    public bool HasOneStepPerFrame
    {
        set
        {
            if (GodotObject.IsInstanceValid(Options.Host))
            {
                Options.Host.HasOneStepPerFrame = value;
            }
        }
    }

    /// <summary>Whether there are no more frames than steps in a second, so that clips and effects go on by a whole step in the frame of one.</summary>
    public bool HasOneFramePerStep
    {
        set
        {
            if (value)
            {
                _mostFramesBefore ??= Engine.MaxFps;
                Engine.MaxFps = _mostFramesBefore is > 0 and var most ? Math.Min(most, World.TicksPerSecond) : World.TicksPerSecond;
            }
            else if (_mostFramesBefore is { } before)
            {
                (_mostFramesBefore, Engine.MaxFps) = (null, before);
            }
        }
    }

    public bool HasCome(double second) => Seconds >= second - 1e-6;

    /// <summary>Whether a second has come that can also lie before the beginning of the scene.</summary>
    public bool IsNear(double second) => Playback.PaceTo(second) == FastForwardPace.Stop;

    public void StandStill()
    {
        _goesOnInTick = false;
        if (!IsStanding)
        {
            SceneTree tree = Options.Host.GetTree();
            (IsStanding, WasPaused, tree.Paused) = (true, tree.Paused, true);
            Options.Host.StopFastForward();
        }
    }

    /// <summary>Takes no step after that of a second in one frame, so that whoever looks in each frame can stand still there.</summary>
    public void StopAt(double second) => _stopsAt = second;

    /// <summary>Stands still once all is loaded, before the scene begins. What comes then is as if it had not stood.</summary>
    public void StandWhenReady() => _standsWhenReady = true;

    /// <summary>Goes on from where it is, without the ends that were set.</summary>
    public void GoOn()
    {
        ForgetEnds();
        LeavePause();
    }

    /// <summary>Goes on as <see cref="GoOn"/>, but only in the next tick, so that clips and effects do not run in a frame without a step.</summary>
    public void GoOnInTick()
    {
        ForgetEnds();
        _goesOnInTick = IsStanding;
    }

    /// <summary>Call it in each tick, before the host.</summary>
    public void BeginTick()
    {
        if (_goesOnInTick)
        {
            LeavePause();
        }
    }

    private void ForgetEnds() => (_stopsAt, _standsWhenReady) = (null, false);

    private void LeavePause()
    {
        _goesOnInTick = false;
        if (!IsStanding)
        {
            return;
        }
        (IsStanding, Options.Host.GetTree().Paused) = (false, WasPaused);
        if (_isLastStepToFollow)
        {
            _isLastStepToFollow = false;
            Follow(World);
        }
    }

    /// <summary>Call it in each frame.</summary>
    public void Update()
    {
        if (!_isSkipping || Options.Host.IsFastForwarding)
        {
            return;
        }
        _isSkipping = false;
        _late.Clear();
        // SceneScripts begins all of them in this frame, which is right only for one of the last step.
        _scripts?.Follow(World.View, _running, 0);
        _late.UnionWith(_running.Where(script => script.Seconds > 1.5 / World.TicksPerSecond));
    }

    /// <summary>Finds the scripts that are on somebody now and began only after a skip, not at their own beginning.</summary>
    public void FindLateScripts(ISet<string> found)
    {
        if (_late.Count == 0)
        {
            return;
        }
        _scripts!.Follow(World.View, _running, 0);
        _late.RemoveWhere(static script => script.HasEnded);
        found.UnionWith(_late.Select(script => $"{script.Name} on {NameOf(script.Who) ?? "somebody"}"));
    }

    /// <summary>Goes on to a second without pictures.</summary>
    /// <param name="second">A second of the scene.</param>
    /// <param name="isWatched">Whether somebody waits before a window, which then still answers.</param>
    public void SkipTo(double second, bool isWatched)
    {
        if (Playback.PaceTo(second) == FastForwardPace.Stop)
        {
            // That of a job before.
            Options.Host.StopFastForward();
        }
        else
        {
            _isSkipping = true;
            Options.Host.FastForward(_ => Playback.PaceTo(second), isWatched ? BudgetWhileSeen : BudgetWhileUnseen);
        }
    }

    public string? NameOf(EntityId who)
    {
        if (Playback.Roles.TryGetValue(who, out string? role))
        {
            return role;
        }
        return World.Exists(who) && !World.View.TryGetName(who, out _) && Options.Entities?.TryGet(World.View, who, out EntityDefinition? definition) == true ? definition.Id.Value : null;
    }

    /// <summary>Lets go of the world, which stays where it is.</summary>
    public void Dispose()
    {
        (WatchedShare, HasOneStepPerFrame, HasOneFramePerStep) = (1, false, false);
        Options.Host.Stepped -= Follow;
        Options.Host.WorldShown -= Lose;
        Playback.Dispose();
    }

    private void Follow(World world)
    {
        if (IsStanding)
        {
            return;
        }
        if (_standsWhenReady && Options.IsReady?.Invoke(world) != false)
        {
            _isLastStepToFollow = true;
            StandStill();
            return;
        }
        Playback.Follow(world, isSeen: !Options.Host.IsFastForwarding);
        Followed?.Invoke(world);
        if (_stopsAt is { } end && HasCome(end))
        {
            // The job stands still once the frame has passed, or clips and effects would stay behind.
            Options.Host.LeaveOutRestOfFrame();
        }
    }

    private void Lose(World world) => Lost?.Invoke();
}
