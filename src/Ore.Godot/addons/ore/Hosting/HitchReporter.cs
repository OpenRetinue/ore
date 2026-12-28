// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Diagnostics;
using System.Globalization;
using Godot;

namespace Ore.Godot;

/// <summary>
/// Writes a line to the log for each frame that takes longer than <see cref="Threshold"/>, with where the physics ticks of the frame
/// spent their time (<see cref="WorldHost.LastTick"/>) and the collections of the garbage collector in it, and every
/// <see cref="TrendInterval"/> a line with the mean and the longest frame. Add it to the tree where hitches are looked for, and take it
/// out when they are not.
/// </summary>
/// <remarks>
/// A frame that is long and has little in the ticks of the host and no collection took its time outside them: in other nodes, such as one that loads
/// a world on a key, in the physics of Godot, the drawing or the waiting for the display. Nothing that the node does on a frame allocates; only a report does.
/// </remarks>
public sealed partial class HitchReporter : Node
{
    private readonly WorldHost _host;
    private long _frameStart;
    private HostPhases _phases;
    private int _ticks;
    private int _collections0;
    private int _collections1;
    private int _collections2;
    private TimeSpan _pause;
    private long _allocated;
    private bool _wasFastForwarding;
    private long _trendStart;
    private int _trendFrames;
    private int _trendHitches;
    private TimeSpan _trendTotal;
    private TimeSpan _trendMost;

    /// <param name="host">Whose ticks are told apart.</param>
    /// <param name="threshold">The length of a frame that is reported; 25 ms by default.</param>
    /// <param name="trendInterval">How often the trend line is written; 10 seconds by default.</param>
    public HitchReporter(WorldHost host, TimeSpan? threshold = null, TimeSpan? trendInterval = null)
    {
        _host = host;
        Threshold = threshold ?? TimeSpan.FromMilliseconds(25);
        TrendInterval = trendInterval ?? TimeSpan.FromSeconds(10);
        // A pause would otherwise be one long frame.
        ProcessMode = ProcessModeEnum.Always;
        // The first to read the frame, and the last to read the tick that the host has made.
        ProcessPriority = int.MinValue;
        ProcessPhysicsPriority = int.MaxValue;
    }

    /// <summary>Told for each frame that is reported, after its line is written.</summary>
    public event Action<HitchReport>? Hitched;

    /// <summary>The length of a frame that is reported.</summary>
    public TimeSpan Threshold { get; set; }

    /// <summary>How often the line with the mean and the longest frame is written; zero for never.</summary>
    public TimeSpan TrendInterval { get; set; }

    public override void _EnterTree()
    {
        _frameStart = 0;
        BeginTrend(0);
    }

    public override void _PhysicsProcess(double delta)
    {
        _phases += _host.LastTick;
        _ticks++;
    }

    public override void _Process(double delta)
    {
        long now = Stopwatch.GetTimestamp();
        int collections0 = GC.CollectionCount(0);
        int collections1 = GC.CollectionCount(1);
        int collections2 = GC.CollectionCount(2);
        TimeSpan pause = GC.GetTotalPauseDuration();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        bool isFirst = _frameStart == 0;
        HitchReport report = new(
            isFirst ? TimeSpan.Zero : Stopwatch.GetElapsedTime(_frameStart, now),
            _ticks,
            _phases,
            (collections0 - _collections0, collections1 - _collections1, collections2 - _collections2),
            pause - _pause,
            allocated - _allocated);
        _frameStart = now;
        _phases = default;
        _ticks = 0;
        _collections0 = collections0;
        _collections1 = collections1;
        _collections2 = collections2;
        _pause = pause;
        _allocated = allocated;
        if (isFirst)
        {
            return;
        }
        // Such a frame is long on purpose.
        bool wasFastForwarding = _wasFastForwarding;
        _wasFastForwarding = _host.IsFastForwarding;
        if (wasFastForwarding || _wasFastForwarding)
        {
            return;
        }
        Count(report.Frame, now);
        if (report.Frame >= Threshold)
        {
            GD.Print(report.ToString());
            Hitched?.Invoke(report);
        }
    }

    private void Count(TimeSpan frame, long now)
    {
        if (_trendStart == 0)
        {
            _trendStart = now;
        }
        _trendFrames++;
        _trendTotal += frame;
        if (frame > _trendMost)
        {
            _trendMost = frame;
        }
        if (frame >= Threshold)
        {
            _trendHitches++;
        }
        if (TrendInterval <= TimeSpan.Zero || Stopwatch.GetElapsedTime(_trendStart, now) < TrendInterval)
        {
            return;
        }
        GD.Print(string.Create(
            CultureInfo.InvariantCulture,
            $"Frames: {_trendFrames} in {Stopwatch.GetElapsedTime(_trendStart, now).TotalSeconds:F1} s, mean {_trendTotal.TotalMilliseconds / _trendFrames:F2} ms, longest {_trendMost.TotalMilliseconds:F1} ms, {_trendHitches} over {Threshold.TotalMilliseconds:F0} ms"));
        BeginTrend(now);
    }

    private void BeginTrend(long now)
    {
        _trendStart = now;
        _trendFrames = 0;
        _trendHitches = 0;
        _trendTotal = TimeSpan.Zero;
        _trendMost = TimeSpan.Zero;
    }
}
