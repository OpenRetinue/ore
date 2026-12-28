// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Presentation.Cameras;

/// <summary>
/// A camera that turns around a point of interest. The player says how it should look, and it goes there smoothly, as it follows the
/// point.
/// </summary>
public sealed class OrbitCamera
{
    private SmoothedValue _x;
    private SmoothedValue _y;
    private SmoothedValue _z;
    private SmoothedValue _facing;
    private SmoothedValue _tilt;

    // The logarithm, so that each step of a wheel looks the same from near and from far.
    private SmoothedValue _zoom;

    private Vector3 _focus;
    private float _facingBefore;
    private bool _isCut = true;

    /// <param name="settings">Its limits.</param>
    /// <param name="facing">As <see cref="CameraPose.Facing"/>.</param>
    /// <param name="tilt">As <see cref="CameraPose.Tilt"/>. The limits hold.</param>
    /// <param name="distance">From the point of interest. The limits hold.</param>
    public OrbitCamera(OrbitCameraSettings settings, float facing, float tilt, float distance)
    {
        Settings = settings;
        LookFrom(facing, tilt, distance);
    }

    /// <summary>With other limits, it goes to the nearest view that they allow.</summary>
    public OrbitCameraSettings Settings
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Check();
            field = value;
            LookFrom(Facing, Tilt, Distance);
        }
    }

    /// <summary>The facing that the player wants. <see cref="Pose"/> gets there smoothly.</summary>
    public float Facing { get; private set; }

    /// <summary>The tilt that the player wants.</summary>
    public float Tilt { get; private set; }

    /// <summary>The distance that the player wants.</summary>
    public float Distance { get; private set; } = 1;

    /// <summary>How it looks now.</summary>
    public CameraPose Pose => new(
        new(_x.Value, _y.Value, _z.Value),
        _facing.Value,
        Math.Clamp(_tilt.Value, Settings.MinTilt, Settings.MaxTilt),
        Math.Clamp(MathF.Exp(_zoom.Value), Settings.MinDistance, Settings.MaxDistance));

    /// <summary>Turns it around the point of interest, by less than half a turn in one frame.</summary>
    /// <param name="facing">Added to the facing, so that a positive angle turns the view to the left.</param>
    /// <param name="tilt">Added to the tilt, so that a positive angle raises the camera.</param>
    public void Turn(float facing, float tilt) => LookFrom(Facing + facing, Tilt + tilt, Distance);

    /// <summary>Changes the distance.</summary>
    /// <param name="factor">By which it is multiplied, such as 0.9 for a step of a wheel.</param>
    public void Zoom(float factor) => LookFrom(Facing, Tilt, Distance * factor);

    /// <summary>Goes to a view, within the limits. It turns the shorter way.</summary>
    /// <param name="facing">As <see cref="CameraPose.Facing"/>.</param>
    /// <param name="tilt">As <see cref="CameraPose.Tilt"/>.</param>
    /// <param name="distance">From the point of interest.</param>
    public void LookFrom(float facing, float tilt, float distance)
    {
        if (!float.IsFinite(facing + tilt + distance))
        {
            throw new ArgumentException($"There is no view with the facing {facing}, the tilt {tilt} and the distance {distance}.");
        }
        Facing = MathF.IEEERemainder(facing, MathF.Tau);
        Tilt = Math.Clamp(tilt, Settings.MinTilt, Settings.MaxTilt);
        Distance = Math.Clamp(distance, Settings.MinDistance, Settings.MaxDistance);
    }

    /// <summary>Lets the next <see cref="Update"/> go to the point of interest and the view at once.</summary>
    public void Cut() => _isCut = true;

    /// <summary>Moves it. Call it once in each frame that is drawn. The first call is a cut.</summary>
    /// <param name="focus">Where the point of interest is now. It may be another one than before.</param>
    /// <param name="seconds">Since the last call.</param>
    public void Update(Vector3 focus, float seconds)
    {
        if (!float.IsFinite(focus.LengthSquared()) || !(float.IsFinite(seconds) && seconds >= 0))
        {
            throw new ArgumentException($"Nothing moves to {focus} in {seconds} seconds.");
        }
        bool isFar = Vector3.Distance(focus, _focus) > Settings.CutDistance;
        _focus = focus;
        if (_isCut || isFar)
        {
            _x.Cut(focus.X);
            _y.Cut(focus.Y);
            _z.Cut(focus.Z);
        }
        if (_isCut)
        {
            _facing.Cut(Facing);
            _facingBefore = Facing;
            _tilt.Cut(Tilt);
            _zoom.Cut(MathF.Log(Distance));
            _isCut = false;
            return;
        }
        _x.Follow(focus.X, seconds, Settings.FocusLag);
        _y.Follow(focus.Y, seconds, Settings.FocusLag);
        _z.Follow(focus.Z, seconds, Settings.FocusLag);
        // The wanted facing goes from half a turn to minus half a turn. The camera must not go all the way back there.
        _facing.Shift(Facing - _facingBefore - MathF.IEEERemainder(Facing - _facingBefore, MathF.Tau));
        _facing.Follow(Facing, seconds, Settings.TurnLag);
        _facingBefore = Facing;
        _tilt.Follow(Tilt, seconds, Settings.TurnLag);
        _zoom.Follow(MathF.Log(Distance), seconds, Settings.ZoomLag);
    }
}
