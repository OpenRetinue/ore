// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Diagnostics;
using Godot;

namespace Ore.Godot;

// What somebody before the window does with the time, for PreviewHand.
public sealed partial class ScenePreview
{
    // For so long after a key or the mouse no frame waits for an order.
    private const double SecondsOfHand = 2;

    private readonly PreviewTransport _transport;
    private readonly PreviewHand? _hand;
    // The frame in which a beginning anew was asked for. It comes in the next one, once the window has said so.
    private ulong? _anewSince;
    private bool _isLoopEnd;
    private long _lastUse = Stopwatch.GetTimestamp();

    /// <summary>What somebody before the window has in hand, or null if there is nobody.</summary>
    internal PreviewHand? Hand => _hand;

    /// <summary>Whether what is done now comes from somebody before the window, and neither from an order nor from the command line.</summary>
    internal bool IsByHand { get; private set; }

    /// <summary>Whether somebody before the window can go to another second. An order at work is done as if nobody were there.</summary>
    internal bool TakesHand => _order is null && _exitCode is null;

    /// <summary>Whether an order makes pictures, in which nothing of the window may be.</summary>
    internal bool MakesPictures => _order?.Job?.Mode is PreviewMode.Look or PreviewMode.Picture;

    /// <summary>The speed that somebody before the window has set, as a share of that of the scene. An order has the full one.</summary>
    internal double WatchedSpeed => _order is null ? _transport.Speed : 1;

    /// <summary>The second at which the scene is, or to which it is on its way.</summary>
    internal double Second => _anewSince is null && _scene?.Seconds is { } second && (IsOver || second >= _wanted.From) ? second : _wanted.From;

    /// <summary>The second that is in the window, or null before the scene begins.</summary>
    internal double? SecondShown => _scene?.Seconds;

    internal double SecondsOfStep => 1.0 / (_scene?.World.TicksPerSecond ?? Engine.PhysicsTicksPerSecond);

    internal bool IsOver => _scene?.Playback.IsOver == true;

    /// <summary>Whether the wanted second is still to come.</summary>
    internal bool IsOnTheWay => _anewSince is not null || (!_isDone && _scene?.HasCome(_wanted.From) != true);

    internal void BeginTick() => _scene?.BeginTick();

    /// <summary>Goes to a second by hand, and on from there unless the transport is paused.</summary>
    internal void Watch(double second)
    {
        if (_faultsOfLoad is not null)
        {
            // The next change of a file begins at the second before.
            return;
        }
        IsByHand = true;
        SetPlace(Math.Max(second, 0));
        _isDone = false;
        if (_scene is null || _anewSince is not null)
        {
            return;
        }
        if (!_scene.IsAlive || _scene.Seconds > _wanted.From + 1e-6)
        {
            (_anewSince, _isLoopEnd) = (Engine.GetProcessFrames(), false);
        }
        else
        {
            BeginJob();
        }
    }

    private void SetPlace(double second) =>
        _wanted = _arguments with { Mode = PreviewMode.Preview, From = second, To = _transport.IsPaused ? second : _transport.FindEnd(second) };

    // It would hold up the hand of somebody.
    private bool IsIdle => _isDone && _anewSince is null && Stopwatch.GetElapsedTime(_hand!.LastUse).TotalSeconds > SecondsOfHand;

    // What plays or loads is in use, but a loop goes on without anybody.
    private double FindSecondsUnused()
    {
        bool isLoop = IsByHand && _transport is { IsPaused: false, Loop: not null };
        if (_order is not null || !(_isDone || isLoop))
        {
            _lastUse = Stopwatch.GetTimestamp();
        }
        return Stopwatch.GetElapsedTime(Math.Max(_lastUse, _hand!.LastUse)).TotalSeconds;
    }

    /// <summary>Says in a few words what the scene does.</summary>
    internal string DescribeState() =>
        _order is not null ? "at an order"
        : _faultsOfLoad is not null ? "fault"
        : _scene is null ? "loads"
        : IsOnTheWay ? $"goes to {PreviewStrip.Write(_wanted.From)} s"
        : !_isDone ? "plays"
        : IsOver ? "at the end"
        : "paused";

    // Gives false if nothing is to be repeated.
    private bool RepeatLoop()
    {
        if (!IsByHand || _transport is not { IsPaused: false, Loop: { } loop } || !_scene!.IsAlive || _scene.Playback.Fault is not null || !_scene.HasCome(loop.From))
        {
            return false;
        }
        SetPlace(loop.From);
        (_anewSince, _isLoopEnd) = (0, true);
        return true;
    }
}
