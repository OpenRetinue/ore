// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Narrative.Scenes;
using Ore.Presentation.Cameras;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>Works out where the camera is while a scene has it, and on the way back to the player. The camera of the player is not moved meanwhile.</summary>
/// <remarks>Where it is in a flight follows from the shots and their times alone, so it is the same after a load. A save does not hold the way back.</remarks>
public sealed class ShotCamera : IDisposable
{
    private readonly OrbitCamera _camera;
    private readonly OrbitCamera _glance;
    private readonly List<ShotPose> _poses = [];
    private readonly List<float?> _shares = [];
    private (EntityId Scene, long Since)? _glanceOf;
    private (ShotPose From, SceneFlight Flight, float Elapsed)? _return;
    private SceneFlight? _returns;
    private ShotPose? _last;
    private IDisposable? _listening;

    /// <param name="camera">The camera of the player.</param>
    /// <param name="glances">The limits and lags for a shot that does not say from where: it looks from the side and the distance of the player, and goes there softly.</param>
    public ShotCamera(OrbitCamera camera, OrbitCameraSettings glances)
    {
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(glances);
        (_camera, _glance) = (camera, new OrbitCamera(glances, camera.Facing, camera.Tilt, camera.Distance));
    }

    /// <summary>Listens for scenes that give the camera back before they end, in place of the world before, until <see cref="Dispose"/>. Without it, that is a cut. The player has the view until a scene of this world takes it.</summary>
    public void Attach(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        Dispose();
        (_glanceOf, _return, _returns, _last) = (null, null, null, null);
        _listening = world.Events.Listen<CameraReturned>(happened => _returns = happened.Event.Flight);
    }

    /// <summary>Tells whether the view is not that of the player, also on the way back.</summary>
    public bool IsOn => _last is not null;

    /// <summary>Gives where the camera is. Call it once for each picture.</summary>
    /// <param name="shots">The shots now, from <see cref="ScenesView.FindShots"/>.</param>
    /// <param name="fieldOfView">How wide the camera of the player sees from side to side, in degrees.</param>
    /// <param name="seconds">Since the last call.</param>
    /// <returns>Where it is, or null if the player has the view.</returns>
    public ShotPose? Follow(IReadOnlyList<SceneShot> shots, float fieldOfView, float seconds)
    {
        ArgumentNullException.ThrowIfNull(shots);
        CameraPose own = _camera.Pose;
        ShotPose player = new(own.Position, own.Orientation, fieldOfView);
        if (shots.Count == 0)
        {
            _glanceOf = null;
            return _last = Return(player, seconds)?.Focused();
        }
        _glance.LookFrom(_camera.Facing, _camera.Tilt, _camera.Distance);
        SceneShot current = shots[^1];
        (_return, _returns) = (null, current.Returns);
        if (current is { Point.From: null, Flight: null })
        {
            return _last = Glance(current, own.Focus, fieldOfView, seconds).Focused();
        }
        _glanceOf = null;
        ShotPose pose = player;
        for (int index = 0; index < shots.Count; index++)
        {
            // One before the last is where it was when the next began.
            float elapsed = index == shots.Count - 1 ? current.Elapsed : shots[index].Elapsed - shots[index + 1].Elapsed;
            pose = Fly(pose, shots[index], elapsed, fieldOfView);
        }
        return _last = pose.Focused();
    }

    /// <summary>Stops listening.</summary>
    public void Dispose()
    {
        _listening?.Dispose();
        _listening = null;
    }

    private ShotPose? Return(ShotPose player, float seconds)
    {
        if (_return is null && _last is { } last && _returns is { } flight)
        {
            _return = (last, flight, 0);
        }
        _returns = null;
        if (_return is not { } way)
        {
            return null;
        }
        float elapsed = way.Elapsed + seconds;
        if (elapsed >= way.Flight.Seconds)
        {
            _return = null;
            return null;
        }
        _return = way with { Elapsed = elapsed };
        return WithLens(Mix([way.From, player], way.Flight, elapsed), way.From, player, way.Flight, elapsed);
    }

    private ShotPose Glance(SceneShot shot, Vector3 focus, float fieldOfView, float seconds)
    {
        if (_glanceOf is null)
        {
            _glance.Cut();
            _glance.Update(_last is null ? focus : shot.Point.At, 0);
        }
        _glanceOf = (shot.Scene, shot.Since);
        _glance.Update(shot.Point.At, seconds);
        CameraPose pose = _glance.Pose;
        return new(pose.Position, pose.Orientation, shot.Point.FieldOfView ?? fieldOfView) { Focus = LensFocus.Of(shot.Point) };
    }

    private ShotPose Fly(ShotPose from, SceneShot shot, float elapsed, float fieldOfView)
    {
        if (shot.Flight is not { } flight || elapsed >= flight.Seconds)
        {
            return PoseOf(shot.Point, fieldOfView);
        }
        if (shot.Start is { } start)
        {
            from = PoseOf(start, fieldOfView);
        }
        _poses.Clear();
        _poses.Add(from);
        _shares.Clear();
        _shares.Add(0);
        foreach (ShotPoint point in shot.Through ?? [])
        {
            _poses.Add(PoseOf(point, fieldOfView));
            _shares.Add(point.ShareOfTime);
        }
        ShotPose to = PoseOf(shot.Point, fieldOfView);
        _poses.Add(to);
        _shares.Add(1);
        return WithLens(
            _shares.FindIndex(1, _shares.Count - 2, static share => share is not null) < 0
                ? Mix(_poses, flight, elapsed)
                : ShotPath.At(_poses, _shares, flight.Easing, elapsed / flight.Seconds),
            from, to, flight, elapsed);
    }

    // The focus and a zoom of its own go from end to end, whatever the camera passes.
    private static ShotPose WithLens(ShotPose pose, in ShotPose from, in ShotPose to, SceneFlight flight, float elapsed)
    {
        pose = pose with { Focus = LensFocus.Lerp(from.Focus, to.Focus, flight.Easing.Ease(elapsed / flight.Seconds)) };
        return flight.Zoom is not { } zoom ? pose
            : pose with { FieldOfView = float.Lerp(from.FieldOfView, to.FieldOfView, zoom.Easing.Ease(Math.Clamp((elapsed - zoom.After) / zoom.Seconds, 0, 1))) };
    }

    private static ShotPose Mix(IReadOnlyList<ShotPose> poses, SceneFlight flight, float elapsed) => ShotPath.At(poses, flight.Easing.Ease(elapsed / flight.Seconds));

    private ShotPose PoseOf(ShotPoint point, float fieldOfView)
    {
        var focus = LensFocus.Of(point);
        if (point.From is not { } from)
        {
            CameraPose glance = new(point.At, _glance.Facing, _glance.Tilt, _glance.Distance);
            return new(glance.Position, glance.Orientation, point.FieldOfView ?? fieldOfView) { Focus = focus };
        }
        Vector3 way = point.At - from;
        CameraPose pose = new(point.At, MathF.Atan2(way.X, way.Z), MathF.Atan2(-way.Y, new Vector2(way.X, way.Z).Length()), way.Length());
        return new(from, pose.Orientation * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -float.DegreesToRadians(point.Roll)), point.FieldOfView ?? fieldOfView) { Focus = focus };
    }
}
