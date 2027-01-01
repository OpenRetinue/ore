// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Plays one scene of a game that was started with <c>--play</c> after <c>--</c>: shows it from a second on and again with each change of the content, does what it is told on the standard input, puts chosen seconds into one
/// picture, records it with Godot's movie maker, or lists what happens. The page <c>docs/programming/previewing-scenes.md</c> has the arguments.</summary>
/// <remarks>It hangs on the root, so it stays while the scene of the game is loaded again. It only reads the world, begins the scene and goes on in talks.</remarks>
public sealed partial class ScenePreview : Node
{
    private const int Failed = 1;
    private const int WrongArguments = 2;

    // Of the clock, for a game that never shows its world or a scene that waits for somebody.
    private const double MostSecondsToBegin = 120;

    // Of the clock, for a scene that stands still, such as in a talk that nobody goes on in.
    private const double MostSecondsWithoutStep = 120;

    private const string NoPictures = "there are no pictures with --headless";

    private static readonly StringName NodeName = "ScenePreview";

    private readonly PreviewArguments _arguments;
    private readonly PreviewFaults _faults;
    private readonly ContentWatcher? _watcher;
    private readonly OrderReader? _orders;
    private readonly Func<Error> _loadAgain;
    private Func<ContentChanges, bool>? _restart;
    private bool _isRestarting;
    private bool _hasPlayed;
    // What is done now, or again after a change.
    private PreviewArguments _wanted;
    private PreviewOrder? _order;
    private string[]? _faultsOfLoad;
    private double? _lastSecond;
    private PlayedScene? _scene;
    private PreviewJob? _job;
    private long _waitingSince = Stopwatch.GetTimestamp();
    private int? _exitCode;
    private bool _isDone;

    private ScenePreview(PreviewArguments arguments, IReadOnlyList<string> furtherFolders, TextReader? orders, Func<Error>? loadAgain)
    {
        (_arguments, _wanted, _loadAgain) = (arguments, arguments, loadAgain ?? (() => GetTree().ReloadCurrentScene()));
        _transport = new PreviewTransport(arguments.From, arguments.To);
        Name = NodeName;
        ProcessMode = ProcessModeEnum.Always;
        _faults = new PreviewFaults(() => _scene?.Seconds is { } second ? Format($"{_arguments.Scene} at {second:0.00} s: ") : "");
        _faults.Added += lines => Cover?.Text = string.Join('\n', lines);
        _faults.BeginLog();
        if (arguments.TakesOrders)
        {
            _orders = new OrderReader(orders ?? OrderReader.OpenStandardInput());
        }
        if (arguments.StaysOpen)
        {
            _watcher = ContentWatcher.TryMake(furtherFolders);
            Cover = new PreviewCover();
            AddChild(Cover);
            _hand = new PreviewHand(this, _transport);
            AddChild(_hand);
        }
        if (arguments.Mode is PreviewMode.Look or PreviewMode.Record && HasNoPictures)
        {
            Fail(NoPictures);
            _exitCode = Failed;
        }
    }

    /// <summary>Told with each answer to an order.</summary>
    internal event Action<string>? Answered;

    /// <summary>Whether the scene is over or the last second is shown.</summary>
    internal bool IsDone => _isDone;

    /// <summary>Lies over what nobody is to see, or null if there is nobody.</summary>
    internal PreviewCover? Cover { get; }

    /// <summary>Begins if the game was started with <c>--play</c>. Call it first of all when the game starts, so that faults of the load are told too, and <see cref="Play"/> once the world is shown.</summary>
    /// <param name="tree">The tree of the game.</param>
    /// <param name="furtherFolders">The folders outside of the project in which content of the game lies too, so that a change there begins the scene anew.</param>
    /// <returns>The preview, which is the same one after the scene of the game was loaded again, or null without <c>--play</c>.</returns>
    public static ScenePreview? TryStart(SceneTree tree, IReadOnlyList<string>? furtherFolders = null)
    {
        ArgumentNullException.ThrowIfNull(tree);
        string[] arguments = OS.GetCmdlineUserArgs();
        return arguments.Contains(PreviewArguments.Play) ? Start(tree, arguments, Engine.GetWriteMoviePath(), furtherFolders) : null;
    }

    internal static ScenePreview Start(
        SceneTree tree, IReadOnlyList<string> arguments, string moviePath, IReadOnlyList<string>? furtherFolders = null, TextReader? orders = null, Func<Error>? loadAgain = null)
    {
        using NodePath path = new(NodeName);
        if (tree.Root.GetNodeOrNull<ScenePreview>(path) is { } present && !present.IsQueuedForDeletion())
        {
            return present;
        }
        bool isRead = PreviewArguments.TryRead(arguments, moviePath, out PreviewArguments? read, out string? fault);
        ScenePreview preview = new(read ?? new PreviewArguments { Scene = new("none"), Mode = PreviewMode.List }, furtherFolders ?? [], orders, loadAgain);
        if (!isRead)
        {
            preview.Fail(fault!);
            preview._exitCode = WrongArguments;
        }
        else if (furtherFolders?.FirstOrDefault(static folder => !Directory.Exists(Locate(folder))) is { } missing)
        {
            preview.Fail($"there is no folder '{missing}' to watch");
        }
        // The root is still adding the scene of the game.
        tree.Root.CallDeferred(Node.MethodName.AddChild, preview);
        return preview;
    }

    /// <summary>Plays the scene in the world that the host shows now.</summary>
    /// <exception cref="InvalidOperationException">The host shows no world.</exception>
    public void Play(ScenePreviewOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (_exitCode is not null)
        {
            return;
        }
        World world = options.Host.World ?? throw new InvalidOperationException($"Show the world before {nameof(Play)}.");
        if (_isRestarting && world == _scene?.World)
        {
            throw new InvalidOperationException($"{nameof(ScenePreviewOptions.Restart)} has to show a fresh world before {nameof(Play)}.");
        }
        Leave();
        (_restart, _hasPlayed) = (options.Restart, true);
        _watcher?.CountsCached = options.Restart is not null;
        (_faultsOfLoad, _waitingSince) = (null, Stopwatch.GetTimestamp());
        options.Prepare?.Invoke(world, _arguments.Scene);
        PlaceOrigin? origin = _arguments.Origin;
        if (_arguments.OriginOf is { } thing)
        {
            if (!world.View.TryFind(thing, out EntityId there))
            {
                Fail($"there is no '{thing}' for --origin");
                Finish();
                return;
            }
            origin = PlaceOrigin.Of(world.View, there);
        }
        ScenePlayback playback = new(options.Scenes, _arguments.Scene, options.Talks, options.IsReady) { SecondsBefore = _arguments.Lead, Origin = origin };
        playback.Begin(world, options.Activator);
        if (_arguments.Mode != PreviewMode.Preview || _arguments.TakesOrders)
        {
            // An order would land a step later with it.
            options.Host.StepsWhileDrawing = false;
        }
        _scene = new PlayedScene(options, world, playback);
        _scene.Lost += Lose;
        if (_hand is not null)
        {
            // The last child of the root gets the keys first, and the scene of the game may have come after it.
            Callable.From(() => GetParent()?.MoveChild(this, -1)).CallDeferred();
        }
        Cover?.IsShown = true;
        BeginJob();
    }

    public override void _Process(double delta)
    {
        _faults.TellLog();
        if (_arguments.IdleTimeout is { } most && _exitCode is null && FindSecondsUnused() > most)
        {
            GD.Print(Format($"SCENE IDLE {_arguments.Scene} ends after {most:0.##} s without use"));
            _exitCode = 0;
        }
        if (_exitCode is { } code)
        {
            Quit(code);
            return;
        }
        if (_watcher?.TakeChange() == true)
        {
            _lastUse = Stopwatch.GetTimestamp();
            if (IsByHand && _order is null)
            {
                SetPlace(Second);
            }
            BeginAnew("since the content has changed");
            return;
        }
        if (_order is null && _orders?.TryTake(out string? line, isIdle: IsIdle) == true)
        {
            _lastUse = Stopwatch.GetTimestamp();
            Take(line);
            return;
        }
        if (_anewSince < Engine.GetProcessFrames())
        {
            BeginAnew(_isLoopEnd ? null : Format($"for second {_wanted.From:0.00}"));
            return;
        }
        if (_isDone)
        {
            return;
        }
        if (_scene?.Seconds is { } second && second != _lastSecond)
        {
            (_lastSecond, _waitingSince) = (second, Stopwatch.GetTimestamp());
        }
        if (_scene?.Seconds is null && Stopwatch.GetElapsedTime(_waitingSince).TotalSeconds > MostSecondsToBegin)
        {
            Fail(_scene is null ? $"the game did not call {nameof(ScenePreview)}.{nameof(Play)}" : "the scene waits and does not begin");
            Finish();
        }
        else if (_job is null)
        {
            // Nothing comes after a start that has failed.
            if (_faults.Lines.Count > 0)
            {
                Finish();
            }
        }
        else
        {
            _scene!.Update();
            _job.Update(GameSpeed.ToSecondsOfPlayer(delta));
            FailWithoutStep();
        }
    }

    private void FailWithoutStep()
    {
        if (_isDone || _order is null)
        {
            return;
        }
        if (_scene!.World.HasFaulted)
        {
            Fail("a step of the world has failed");
            Finish();
        }
        else if (Stopwatch.GetElapsedTime(_waitingSince).TotalSeconds > MostSecondsWithoutStep)
        {
            Fail(Format($"the scene has stood still for {MostSecondsWithoutStep} s"));
            Finish();
        }
    }

    private void Take(string line)
    {
        if (!PreviewOrder.TryRead(line, _arguments, out PreviewOrder? order, out string? fault))
        {
            Answer(line, [fault]);
            return;
        }
        if (order.Job is not { } wanted)
        {
            Answer(line, _faults.Lines);
            _exitCode = 0;
            return;
        }
        if (HasNoPictures && wanted.Mode is PreviewMode.Look or PreviewMode.Picture)
        {
            Answer(line, [NoPictures]);
            return;
        }
        (_order, _wanted, _isDone, IsByHand, _anewSince) = (order, wanted, false, false, null);
        _hand!.GiveWay(MakesPictures);
        if (wanted.Mode == PreviewMode.Preview)
        {
            _transport.Range = (wanted.From, wanted.To);
        }
        bool isAnew = _faultsOfLoad is not null ? wanted.Mode == PreviewMode.Stand
            : _scene is { IsAlive: false } || (wanted.Mode == PreviewMode.Stand ? _scene?.Seconds is not null : _scene?.Seconds > wanted.From + 1e-6);
        if (isAnew || _watcher?.HasChanged() == true)
        {
            BeginAnew($"for '{line}'");
        }
        else if (_faultsOfLoad is not null)
        {
            _isDone = true;
            Answer(line, _faultsOfLoad);
            EndOrder();
        }
        else if (_scene is not null)
        {
            Cover!.Text = "";
            BeginJob();
        }
        // Else it begins once the game has loaded.
    }

    private void BeginJob()
    {
        _job?.Dispose();
        if (!IsByHand)
        {
            _transport.IsPaused = _wanted.Mode != PreviewMode.Preview;
        }
        (_isDone, _waitingSince) = (false, Stopwatch.GetTimestamp());
        _job = PreviewJob.Make(this, _wanted, _scene!);
        _job.Begin();
    }

    private void Answer(string line, IReadOnlyList<string> faults, PreviewJob? job = null, string? path = null)
    {
        string text = PreviewAnswer.Write(line, faults, job, path);
        GD.Print($"ANSWER {text}");
        Answered?.Invoke(text);
    }

    private void EndOrder()
    {
        _order = null;
        // The next answer has what comes from here on.
        _faults.Clear();
        if (_wanted.Mode != PreviewMode.Preview)
        {
            // Only what somebody watches is played again after a change.
            _wanted = _arguments with { Mode = PreviewMode.Stand, From = 0, To = null };
        }
    }

    public override void _ExitTree()
    {
        // A game that quits by itself would keep them.
        _faults.TellLog();
        Leave();
        _watcher?.Dispose();
        _faults.Dispose();
    }

    private void Lose()
    {
        if (_isDone || _isRestarting)
        {
            return;
        }
        Fail("the game has shown another world");
        Finish();
    }

    // A loop would fill the output with it, and gives no reason.
    private void BeginAnew(string? why)
    {
        _job?.Dispose();
        (_job, _anewSince) = (null, null);
        // Before the load, so that what changes during it counts as a change.
        _watcher?.Remember();
        _faultsOfLoad = null;
        _faults.Clear();
        (_isDone, _waitingSince) = (false, Stopwatch.GetTimestamp());
        Cover!.Text = "";
        Cover.KeepsText = false;
        if (why is not null)
        {
            GD.Print($"SCENE again, {why}");
        }
        if (_restart is not null && TryRestart(_restart))
        {
            return;
        }
        Leave();
        _restart = null;
        _watcher?.AcceptContent();
        Cover.IsShown = true;
        GetTree().Paused = false;
        if (_loadAgain() is not Error.Ok and var error)
        {
            Fail($"the scene of the game cannot be loaded again: {error}");
        }
    }

    // Gives false if the game cannot, and then all is to be loaded.
    private bool TryRestart(Func<ContentChanges, bool> restart)
    {
        SceneTree tree = GetTree();
        PlayedScene? before = _scene;
        // The game finds its own pause, and not that of a scene that stands still.
        tree.Paused = before is null ? false : before.IsStanding ? before.WasPaused : tree.Paused;
        (_isRestarting, _hasPlayed) = (true, false);
        bool hasThrown = false;
        try
        {
            if (!restart(_watcher?.FindChanges() ?? new ContentChanges([], [], [])))
            {
                // The load tells again what is wrong.
                _faults.ForgetLog();
                _faults.Clear();
                return false;
            }
        }
        catch (Exception error)
        {
            hasThrown = true;
            GD.PushError(error.ToString());
        }
        finally
        {
            _isRestarting = false;
        }
        _faults.TellLog();
        if (_hasPlayed && !hasThrown)
        {
            _watcher?.Accept();
            return true;
        }
        if (_faults.Lines.Count == 0)
        {
            Fail($"{nameof(ScenePreviewOptions.Restart)} did not call {nameof(ScenePreview)}.{nameof(Play)}");
        }
        if (_scene is not null && _scene == before && before.IsAlive)
        {
            before.StandStill();
        }
        else
        {
            // Nobody knows what the game has done by then, so all is loaded the next time.
            Leave();
            _restart = null;
        }
        tree.Paused = true;
        Cover!.KeepsText = true;
        (_isDone, _faultsOfLoad) = (true, [.. _faults.Lines]);
        if (_order is not null)
        {
            Answer(_order.Line, _faults.Lines);
            EndOrder();
        }
        else
        {
            GD.Print($"SCENE FAILED {_arguments.Scene} did not begin again. It tries again when a content file changes.");
        }
        return true;
    }

    // The world is left where it is.
    private void Leave()
    {
        _job?.Dispose();
        _scene?.Dispose();
        (_job, _scene) = (null, null);
    }

    /// <summary>Ends the job, whether it came to its last second or not.</summary>
    internal void Finish()
    {
        if (_isDone)
        {
            return;
        }
        _isDone = true;
        _faults.TellLog();
        string upTo = _scene?.Seconds is not { } second ? "did not begin"
            : _scene.HasCome(_wanted.From) ? Format($"{_wanted.From:0.00}-{second:0.00} s")
            : Format($"was over at {second:0.00} s");
        PreviewJob? job = _job;
        string? cut = job?.FindCut();
        job?.Stop();
        if (!_arguments.StaysOpen)
        {
            // The world goes on until the game has ended.
            _scene?.Dispose();
            _scene = null;
        }
        else if (_scene is not null)
        {
            _scene.StandStill();
            _transport.IsPaused |= !RepeatLoop();
        }
        else
        {
            _faultsOfLoad = [.. _faults.Lines];
            GetTree().Paused = true;
        }
        string? path = _wanted.FindResultPath() is { } file ? Locate(file) : null;
        if (job is null || path is null)
        {
            End(isSaved: false);
            return;
        }
        job.Save(path, End);

        void End(bool isSaved)
        {
            if (_order is not null)
            {
                Answer(_order.Line, _faults.Lines, job, isSaved ? path : null);
                EndOrder();
                return;
            }
            if (IsByHand)
            {
                return;
            }
            if (_arguments.StaysOpen)
            {
                GD.Print($"SCENE {(_faults.Lines.Count == 0 ? "OK" : "FAILED")} {_arguments.Scene} {upTo}. It begins again when a content file changes.");
                return;
            }
            GD.Print($"SCENE {(_faults.Lines.Count == 0 ? "OK" : "FAILED")} {_arguments.Scene} {upTo}{job?.Made}, {path}");
            if (cut is not null)
            {
                GD.Print($"CUT {cut}");
            }
            _exitCode = _faults.Lines.Count == 0 ? 0 : Failed;
        }
    }

    private void Quit(int code)
    {
        SetProcess(false);
        Callable.From(EndGame).CallDeferred();

        void EndGame()
        {
            GetTree().CurrentScene?.Free();
            Finalizers.RunBeforeQuitting();
            GetTree().Quit(code);
        }
    }

    internal void Fail(string text) => _faults.Fail(text);

    internal void Warn(string text) => _faults.Warn(text);

    private static bool HasNoPictures => DisplayServer.GetName() == "headless";

    // As Godot does it for the film.
    internal static string Locate(string path) => Path.IsPathRooted(path) ? path : Path.Combine(ProjectSettings.GlobalizePath("res://"), path);

    internal static string Format(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
