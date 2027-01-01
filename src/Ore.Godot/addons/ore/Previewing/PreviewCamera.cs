// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Diagnostics;
using Godot;

namespace Ore.Godot;

/// <summary>A camera that somebody moves freely through a previewed scene, as in the editor of Godot: with the right mouse button held, the mouse turns it, the keys move it and the wheel sets how fast.
/// It is in the tree only while it has the picture, since a camera of the game would else not get it by itself.</summary>
internal sealed partial class PreviewCamera : Camera3D
{
    // Those of the editor.
    private const float RadiansPerPixel = 0.25f * MathF.PI / 180;
    private const float FactorOfWheel = 1.08f;
    private const float FactorOfShift = 3;
    private const float MostTilt = (MathF.PI / 2) - 0.01f;

    // A frame that took long moves it no further than this.
    private const double MostSecondsOfFrame = 0.1;

    private float _metersPerSecond = 5;
    private long _lastFrame;
    private Camera3D? _ofGame;
    private Input.MouseModeEnum? _mouseBefore;

    public PreviewCamera()
    {
        ProcessMode = ProcessModeEnum.Always;
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        TopLevel = true;
    }

    public bool IsOn => IsInsideTree();

    /// <summary>Takes the picture from the camera that has it, at its place.</summary>
    /// <param name="parent">Gets it as a child.</param>
    public void TurnOn(Node parent)
    {
        if (IsOn || parent.GetViewport().GetCamera3D() is not { } shown)
        {
            return;
        }
        parent.AddChild(this);
        _ofGame = shown;
        (Projection, KeepAspect, Fov, Size, Near, Far) = (shown.Projection, shown.KeepAspect, shown.Fov, shown.Size, shown.Near, shown.Far);
        CameraAttributes? attributes = WithoutBlur(shown.Attributes);
        (CullMask, Environment, Attributes) = (shown.CullMask, shown.Environment, attributes);
        GC.KeepAlive(attributes);
        Vector3 forward = -shown.GlobalBasis.Z;
        GlobalTransform = new(Basis.FromEuler(new(MathF.Asin(Math.Clamp(forward.Y, -1, 1)), MathF.Atan2(-forward.X, -forward.Z), 0)), shown.GlobalPosition);
        MakeCurrent();
    }

    /// <summary>Gives the picture back to the camera of the game.</summary>
    public void TurnOff()
    {
        if (!IsOn)
        {
            return;
        }
        LetGoOfMouse();
        if (IsInstanceValid(_ofGame) && _ofGame!.IsInsideTree())
        {
            _ofGame.MakeCurrent();
        }
        // Else that of a game which has been loaded again gets it now.
        _ofGame = null;
        GetParent().RemoveChild(this);
    }

    /// <summary>Takes what is for it, and gives whether it was.</summary>
    public bool TryTake(InputEvent input)
    {
        if (!IsOn || !IsHeld)
        {
            return false;
        }
        switch (input)
        {
            case InputEventMouseMotion motion:
                Vector3 turn = Rotation;
                Vector2 way = motion.ScreenRelative * RadiansPerPixel;
                Rotation = new(Math.Clamp(turn.X - way.Y, -MostTilt, MostTilt), turn.Y - way.X, 0);
                return true;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                if (wheel.Pressed)
                {
                    _metersPerSecond = Math.Clamp(_metersPerSecond * (wheel.ButtonIndex == MouseButton.WheelUp ? FactorOfWheel : 1 / FactorOfWheel), 0.1f, 200);
                }
                return true;
            case InputEventKey { PhysicalKeycode: Key.W or Key.A or Key.S or Key.D or Key.E or Key.Q or Key.Shift }:
                return true;
            default:
                return false;
        }
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera3D() is { } shown && shown != this)
        {
            // Such as that of a game which has been loaded again.
            _ofGame = shown;
            MakeCurrent();
        }
        // By the clock, since the game can be slow and stands still in a pause.
        double seconds = Math.Min(Stopwatch.GetElapsedTime(_lastFrame).TotalSeconds, MostSecondsOfFrame);
        _lastFrame = Stopwatch.GetTimestamp();
        if (!IsHeld)
        {
            LetGoOfMouse();
            return;
        }
        if (_mouseBefore is null)
        {
            (_mouseBefore, Input.MouseMode) = (Input.MouseMode, Input.MouseModeEnum.Captured);
        }
        Vector3 way = new(Along(Key.D, Key.A), Along(Key.E, Key.Q), Along(Key.S, Key.W));
        GlobalPosition += GlobalBasis * way.LimitLength() * (float)seconds * _metersPerSecond * (Input.IsPhysicalKeyPressed(Key.Shift) ? FactorOfShift : 1);
    }

    private static bool IsHeld => Input.IsMouseButtonPressed(MouseButton.Right);

    private static float Along(Key on, Key back) => (Input.IsPhysicalKeyPressed(on) ? 1 : 0) - (Input.IsPhysicalKeyPressed(back) ? 1 : 0);

    // What is soft for the camera of the scene is what somebody may want to look at.
    private static CameraAttributes? WithoutBlur(CameraAttributes? attributes)
    {
        if (attributes is not CameraAttributesPractical { } lens)
        {
            return attributes;
        }
        CameraAttributesPractical sharp = (CameraAttributesPractical)lens.Duplicate();
        (sharp.DofBlurNearEnabled, sharp.DofBlurFarEnabled) = (false, false);
        return sharp;
    }

    private void LetGoOfMouse()
    {
        if (_mouseBefore is { } before)
        {
            (_mouseBefore, Input.MouseMode) = (null, before);
        }
    }
}
