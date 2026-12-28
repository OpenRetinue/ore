// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;

namespace Ore.Godot;

/// <summary>
/// Sets how fast the game runs, while anything wants it slower. Whoever does, such as the wheel of the abilities, takes a <see cref="Hold"/>, and they may end in any order: the
/// slowest counts, also beside what the rules of the world say in <see cref="Ore.Simulation.WorldView.GetTimeScale"/>. Nothing else may call <see cref="WorldHost.SetSpeed"/>, which carries it out.
/// </summary>
/// <remarks>A hold is a share of <see cref="SpeedByPlayer"/>, so that slow motion is slower than the game also for a player who has the whole game run at half its speed.
/// During <see cref="WorldHost.FastForward"/> the holds are set aside, since it takes its steps in the physics ticks, of which a slow game has few. Make one for a host. It goes with
/// that, and stays as it is while other worlds are shown.</remarks>
public sealed class GameSpeed
{
    // Godot works out the seconds of a frame at its beginning, and the scale can change in the steps and scripts of that frame.
    private static (ulong Frame, double Scale)? _begun;

    private readonly WorldHost _host;
    private readonly List<SpeedHold> _holds = [];
    private readonly List<SpeedHold> _alone = [];
    private double _byPlayer = 1;
    private double _slowMotionByPlayer = 1;
    private double _byWorld = 1;
    private bool _isLeft;
    private bool _areSetAside;

    // The passage: the speed that the host has now, that at the beginning and how long it has gone on.
    private double _shown = 1;
    private double _from = 1;
    private double _passedSeconds;

    /// <param name="host">Whose world runs at this speed.</param>
    public GameSpeed(WorldHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
        host.FramePassed += Pass;
        host.WorldShown += world =>
        {
            (_byWorld, _isLeft) = (world.View.GetTimeScale(), false);
            Apply(atOnce: true);
        };
    }

    /// <summary>Raised after <see cref="Speed"/> changed, at the beginning of the passage to it.</summary>
    public event Action? Changed;

    /// <summary>The speed that the game has, or is on the way to. 1 is the normal one.</summary>
    public double Speed { get; private set; } = 1;

    /// <summary>Whether slow motion is on, by the player, a hold or the world, also while it is set aside.</summary>
    public bool IsSlowed => SlowestShare < 1;

    /// <summary>How fast the player wants the whole game, which can be above 1. The holds are shares of it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is not above 0, or not finite.</exception>
    public double SpeedByPlayer
    {
        get => _byPlayer;
        set
        {
            ThrowIfNoSpeed(value);
            _byPlayer = value;
            Apply();
        }
    }

    /// <summary>The slow motion of the player, as a share of the speed, or 1 for none. A game sets it when a key goes down and back when it comes up, or changes it with each
    /// press. It stays while holds come and go.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is not above 0, or above 1.</exception>
    public double SlowMotionByPlayer
    {
        get => _slowMotionByPlayer;
        set
        {
            ThrowIfNoShare(value);
            _slowMotionByPlayer = value;
            Apply();
        }
    }

    /// <summary>How long the passage from one speed to another takes, in seconds of the player. With 0 there is none.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is negative, or not finite.</exception>
    public double PassageSeconds
    {
        get;
        set
        {
            if (!(value >= 0 && double.IsFinite(value)))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "It needs to be 0 or more.");
            }
            field = value;
        }
    } = 0.2;

    /// <summary>Slows the game until the result is disposed of. Disposing of it again does nothing.</summary>
    /// <param name="share">The share of <see cref="SpeedByPlayer"/> that is left, such as 0.25.</param>
    /// <exception cref="ArgumentOutOfRangeException">It is not above 0, or above 1.</exception>
    public IDisposable Hold(double share)
    {
        ThrowIfNoShare(share);
        return Take(_holds, share, atOnce: false);
    }

    /// <summary>Gives the game this speed until the result is disposed of, whatever the player and the holds say, such as to run through a scene. It begins and ends without a
    /// passage. Of several, the last counts.</summary>
    /// <param name="speed">The speed, which can be above 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">It is not above 0, or not finite.</exception>
    public IDisposable HoldAlone(double speed)
    {
        ThrowIfNoSpeed(speed);
        return Take(_alone, speed, atOnce: true);
    }

    /// <summary>Ends every hold and what the player set, and has the normal speed at once. Call it when the game is left, while the host is still there, since the speed of the engine
    /// outlives a scene. What slows the world counts again once a world is shown.</summary>
    public void Clear()
    {
        _holds.Clear();
        _alone.Clear();
        (_byPlayer, _slowMotionByPlayer, _byWorld, _isLeft) = (1, 1, 1, true);
        Apply(atOnce: true);
    }

    /// <summary>What a frame has lasted for the player, for what is to go on at normal speed: <c>GameSpeed.ToSecondsOfPlayer(delta)</c> in
    /// <see cref="Node._Process"/>.</summary>
    /// <param name="delta">The time that Godot gives, which counts at the <see cref="Engine.TimeScale"/> with which the frame began.</param>
    public static double ToSecondsOfPlayer(double delta)
    {
        double scale = _begun is { } begun && begun.Frame == Engine.GetProcessFrames() ? begun.Scale : Engine.TimeScale / WatchedShare;
        return scale > 0 ? delta / scale : 0;
    }

    /// <summary>What <see cref="WorldHost.WatchedShare"/> makes of the scale of the engine, after rounding.</summary>
    internal static double WatchedShare { get; set; } = 1;

    /// <summary>Keeps the scale with which this frame began. Call it in the frame before the scale changes; the first call counts.</summary>
    internal static void KeepScaleOfFrame()
    {
        ulong frame = Engine.GetProcessFrames();
        if (_begun?.Frame != frame)
        {
            _begun = (frame, Engine.TimeScale / WatchedShare);
        }
    }

    internal static void ForgetScaleOfFrame() => _begun = null;

    private double SlowestShare
    {
        get
        {
            double slowest = Math.Min(_slowMotionByPlayer, _byWorld);
            foreach (SpeedHold hold in _holds)
            {
                slowest = Math.Min(slowest, hold.Speed);
            }
            return slowest;
        }
    }

    private SpeedHold Take(List<SpeedHold> among, double speed, bool atOnce)
    {
        SpeedHold hold = new(this, speed, among, atOnce);
        among.Add(hold);
        Apply(atOnce);
        return hold;
    }

    private void Apply(bool atOnce = false)
    {
        _areSetAside = _host.IsFastForwarding;
        double speed = _alone.Count > 0 ? _alone[^1].Speed : _areSetAside ? Math.Max(1, _byPlayer) : _byPlayer * SlowestShare;
        bool hasChanged = speed != Speed;
        if (hasChanged)
        {
            (Speed, _from, _passedSeconds) = (speed, _shown, 0);
        }
        if (atOnce || _areSetAside || PassageSeconds == 0)
        {
            Show(speed);
        }
        if (hasChanged)
        {
            Changed?.Invoke();
        }
    }

    // By equal factors, so that slowing down looks like speeding up. In small steps the picture between two physics ticks does not jump back, as it can when a tick is suddenly four
    // times as long.
    private void Pass(double seconds)
    {
        double byWorld = _isLeft ? 1 : _host.World?.View.GetTimeScale() ?? 1;
        if (_areSetAside != _host.IsFastForwarding || byWorld != _byWorld)
        {
            _byWorld = byWorld;
            Apply();
        }
        if (_shown == Speed)
        {
            return;
        }
        _passedSeconds += seconds;
        Show(_passedSeconds >= PassageSeconds ? Speed : _from * Math.Pow(Speed / _from, _passedSeconds / PassageSeconds));
    }

    private void Show(double speed)
    {
        if (_host.World is not null)
        {
            _host.SetSpeed(speed);
            _shown = speed;
        }
    }

    private static void ThrowIfNoSpeed(double speed)
    {
        if (!(speed > 0 && double.IsFinite(speed)))
        {
            throw new ArgumentOutOfRangeException(nameof(speed), speed, "A speed is above 0.");
        }
    }

    private static void ThrowIfNoShare(double share)
    {
        if (!(share is > 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(share), share, "A share is above 0 and at most 1.");
        }
    }

    private sealed class SpeedHold(GameSpeed owner, double speed, List<SpeedHold> among, bool atOnce) : IDisposable
    {
        public double Speed { get; } = speed;

        public void Dispose()
        {
            if (among.Remove(this))
            {
                owner.Apply(atOnce);
            }
        }
    }
}
