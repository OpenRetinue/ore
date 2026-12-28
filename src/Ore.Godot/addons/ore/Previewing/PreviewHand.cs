// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System.Collections.Generic;
using System.Diagnostics;
using Godot;

namespace Ore.Godot;

/// <summary>What somebody before the window of a <see cref="ScenePreview"/> has in hand: takes the keys and the mouse before the game does, and carries out each <see cref="PreviewAction"/>.</summary>
internal sealed partial class PreviewHand : Node
{
    private const double SecondsOfJump = 5;
    private const double SecondsOfShortJump = 1;

    private readonly ScenePreview _preview;
    private readonly PreviewStrip _strip = new();
    private readonly HashSet<Key> _held = [];

    /// <param name="preview">Plays the scene.</param>
    /// <param name="transport">Where the seconds, the speed and the loop are set.</param>
    public PreviewHand(ScenePreview preview, PreviewTransport transport)
    {
        (_preview, Transport) = (preview, transport);
        ProcessMode = ProcessModeEnum.Always;
        // Before the host and whatever goes on with it.
        ProcessPhysicsPriority = int.MinValue;
        AddChild(_strip);
    }

    public PreviewTransport Transport { get; }

    public PreviewCamera Camera { get; } = new();

    /// <summary>When a key or the mouse was used last, by <see cref="Stopwatch"/>.</summary>
    public long LastUse { get; private set; } = Stopwatch.GetTimestamp();

    /// <summary>Leaves the picture to an order, as if nobody had touched it.</summary>
    /// <param name="makesPictures">Whether nothing of the window may be in it.</param>
    public void GiveWay(bool makesPictures)
    {
        Camera.TurnOff();
        _strip.Visible = !makesPictures;
    }

    public void Do(PreviewAction action)
    {
        switch (action)
        {
            case PreviewAction.ToggleKeys:
                _strip.ShowsKeys = !_strip.ShowsKeys;
                return;
            case PreviewAction.SlowDown:
                Transport.SlowDown();
                return;
            case PreviewAction.SpeedUp:
                Transport.SpeedUp();
                return;
            case PreviewAction.TakeFullSpeed:
                Transport.TakeFullSpeed();
                return;
            default:
                break;
        }
        if (!_preview.TakesHand)
        {
            return;
        }
        double second = _preview.Second;
        switch (action)
        {
            case PreviewAction.PauseOrGoOn:
                Transport.IsPaused = !Transport.IsPaused;
                _preview.Watch(Transport.IsPaused ? second : Transport.FindStart(second, _preview.IsOver));
                return;
            case PreviewAction.StepOn:
                Transport.IsPaused = true;
                _preview.Watch(second + _preview.SecondsOfStep);
                return;
            case PreviewAction.StepBack:
                Transport.IsPaused = true;
                _preview.Watch(second - _preview.SecondsOfStep);
                return;
            case PreviewAction.JumpOn:
                _preview.Watch(second + SecondsOfJump);
                return;
            case PreviewAction.JumpBack:
                _preview.Watch(second - SecondsOfJump);
                return;
            case PreviewAction.JumpOnShort:
                _preview.Watch(second + SecondsOfShortJump);
                return;
            case PreviewAction.JumpBackShort:
                _preview.Watch(second - SecondsOfShortJump);
                return;
            case PreviewAction.SetLoopEnd or PreviewAction.LoopRange:
                if (action == PreviewAction.SetLoopEnd)
                {
                    Transport.SetLoopEnd(second);
                }
                else
                {
                    Transport.ToggleLoopOfRange();
                }
                _preview.Watch(Transport.IsPaused ? second : Transport.FindStart(second, _preview.IsOver));
                return;
            case PreviewAction.ToggleFreeCamera:
                if (Camera.IsOn)
                {
                    Camera.TurnOff();
                }
                else
                {
                    TurnCameraOn();
                }
                return;
            default:
                return;
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey or InputEventMouse)
        {
            LastUse = Stopwatch.GetTimestamp();
        }
        if (TryTake(@event))
        {
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _PhysicsProcess(double delta) => _preview.BeginTick();

    public override void _Process(double delta)
    {
        _strip.Visible = !_preview.MakesPictures;
        _strip.Tell(_preview.SecondShown, _preview.DescribeState(), _preview.WatchedSpeed, Transport);
    }

    public override void _ExitTree()
    {
        if (Camera.GetParent() is null)
        {
            Camera.Free();
        }
    }

    private bool TryTake(InputEvent input)
    {
        if (Camera.TryTake(input))
        {
            return true;
        }
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Right } button)
        {
            if (button.Pressed && _preview.TakesHand && !Camera.IsOn)
            {
                TurnCameraOn();
            }
            return true;
        }
        if (input is not InputEventKey key)
        {
            return false;
        }
        if (!key.Pressed)
        {
            // The game has not heard that it went down.
            return _held.Remove(key.PhysicalKeycode);
        }
        if (!PreviewKeys.TryFind(key, out PreviewAction action))
        {
            return false;
        }
        _held.Add(key.PhysicalKeycode);
        // What comes from a held key while the one before is still at work would go on after the key.
        if (!key.Echo || (PreviewKeys.Repeats(action) && !_preview.IsOnTheWay))
        {
            Do(action);
        }
        return true;
    }

    private void TurnCameraOn()
    {
        Camera.TurnOn(this);
        if (!_preview.IsByHand)
        {
            // So that a change of a file comes back to what is looked at.
            _preview.Watch(_preview.Second);
        }
    }
}
