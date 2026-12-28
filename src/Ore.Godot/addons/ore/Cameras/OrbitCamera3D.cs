// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using Godot;
using Ore.Presentation.Cameras;
using Ore.Presentation.Scenes;

namespace Ore.Godot;

/// <summary>Looks at a point of interest and turns around it. The game says who or what that is, and passes on what the player does to
/// <see cref="View"/>.</summary>
[GlobalClass]
public sealed partial class OrbitCamera3D : Camera3D
{
    private Node3D? _followed;
    private Vector3? _point;
    // How much of the range of Godot a blur of 1 is, in a picture of 1080 lines.
    private const float MostBlur = 0.3f;
    private const float LinesOfBlur = 1080;

    private (KeepAspectEnum Keeps, float Degrees)? _own;
    private CameraAttributesPractical? _lens;
    private (CameraAttributes? Attributes, bool IsBlurred) _ownLens;

    public OrbitCamera3D()
    {
        // It moves in each drawn frame by itself, and also in a pause.
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        ProcessMode = ProcessModeEnum.Always;
        TopLevel = true;
    }

    /// <summary>The limits, and how the player wants to look. Without it the camera does not move.</summary>
    public OrbitCamera? View { get; set; }

    /// <summary>From the place of whoever it follows to the point it looks at, such as up to the chest.</summary>
    public Vector3 Offset { get; set; }

    /// <summary>Where it is in place of <see cref="View"/>, such as from <see cref="ShotCamera.Follow"/>. The view goes on following meanwhile, and has the picture again with
    /// null.</summary>
    public ShotPose? Shot { get; set; }

    /// <summary>What shakes the picture, with a <see cref="Shot"/> and without.</summary>
    public CameraShakes? Shakes { get; set; }

    /// <summary>Whether <see cref="View"/> moves as fast as ever while the game runs slower or faster, see <see cref="GameSpeed"/>. A <see cref="Shot"/> and the
    /// <see cref="Shakes"/> belong to what happens in the world and keep its time.</summary>
    public bool IgnoreTimeScale { get; set; }

    /// <summary>How wide it sees from side to side without a <see cref="Shot"/>, in degrees.</summary>
    public float FieldOfViewAcross
    {
        get
        {
            (KeepAspectEnum keeps, float degrees) = _own ?? (KeepAspect, Fov);
            Vector2 size = GetViewport().GetVisibleRect().Size;
            return keeps == KeepAspectEnum.Width ? degrees : Mathf.RadToDeg(2 * Mathf.Atan(Mathf.Tan(Mathf.DegToRad(degrees) / 2) * size.X / size.Y));
        }
    }

    /// <summary>Follows somebody from now on, such as the selected member of the party. When that node is gone, the camera stays where
    /// it was last.</summary>
    /// <param name="node">A node of <see cref="WorldHost"/> or any other.</param>
    public void Follow(Node3D node) => _followed = node;

    /// <summary>Looks at a fixed point from now on.</summary>
    /// <param name="point">In the world. <see cref="Offset"/> is not added.</param>
    public void StayAt(Vector3 point)
    {
        _followed = null;
        _point = point;
    }

    public override void _Process(double delta)
    {
        Focus(Shot);
        if (IsInstanceValid(_followed) && _followed!.IsInsideTree())
        {
            _point = _followed.GetGlobalTransformInterpolated().Origin + Offset;
        }
        if (View is not null && _point is { } point)
        {
            View.Update(point.ToNumerics(), (float)(IgnoreTimeScale ? GameSpeed.ToSecondsOfPlayer(delta) : delta));
        }
        if (Shot is { } shot)
        {
            _own ??= (KeepAspect, Fov);
            (KeepAspect, Fov) = (KeepAspectEnum.Width, shot.FieldOfView);
            Place(shot.Position, shot.Orientation, (float)delta);
            return;
        }
        if (_own is { } own)
        {
            (KeepAspect, Fov, _own) = (own.Keeps, own.Degrees, null);
        }
        if (View is not null && _point is not null)
        {
            Place(View.Pose.Position, View.Pose.Orientation, (float)delta);
        }
    }

    // The attributes cost time in each frame, so they are there only while something is soft.
    private void Focus(in ShotPose? shot)
    {
        if (shot is not { FocusDistance: { } meters, Blur: > 0 and var blur })
        {
            if (_ownLens.IsBlurred)
            {
                (Attributes, _ownLens) = (_ownLens.Attributes, default);
            }
            return;
        }
        if (!_ownLens.IsBlurred)
        {
            _ownLens = (Attributes, true);
            _lens ??= MakeLens();
            Attributes = _lens;
        }
        // Godot counts the blur in pixels.
        int lines = GetViewport() switch { Window window => window.Size.Y, SubViewport part => part.Size.Y, _ => (int)LinesOfBlur };
        _lens!.DofBlurAmount = blur * MostBlur * lines * GetViewport().Scaling3DScale / LinesOfBlur;
        _lens.DofBlurNearDistance = _lens.DofBlurFarDistance = meters;
    }

    // With the exposure that the game has set. Below 0 a transition is that of a real lens.
    private CameraAttributesPractical MakeLens()
    {
        CameraAttributesPractical lens = (Attributes ?? GetWorld3D().CameraAttributes) is CameraAttributesPractical own ? (CameraAttributesPractical)own.Duplicate() : new();
        (lens.DofBlurNearEnabled, lens.DofBlurFarEnabled, lens.DofBlurNearTransition, lens.DofBlurFarTransition) = (true, true, -1, -1);
        return lens;
    }

    private void Place(System.Numerics.Vector3 position, System.Numerics.Quaternion orientation, float seconds)
    {
        System.Numerics.Vector3? focus = _point?.ToNumerics();
        (position, orientation) = Shakes?.Shake(position, orientation, seconds, focus) ?? (position, orientation);
        GlobalTransform = new(new Basis(orientation.ToGodot()), position.ToGodot());
    }
}
