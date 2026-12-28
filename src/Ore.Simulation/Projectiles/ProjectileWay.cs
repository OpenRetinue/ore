// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Projectiles;

/// <summary>The way of a projectile in one step, if nothing stops it. Its parts go from 0 to 1.</summary>
internal readonly struct ProjectileWay
{
    // In radians. The straight pieces of a circle are nowhere farther from it than a hundredth of its radius.
    private const float LongestPiece = 0.25f;

    private readonly Vector3 _start;
    private readonly Vector3 _way;
    private readonly Vector3 _velocity;
    private readonly Vector3 _velocityAfter;
    private readonly Vector3 _forward;

    // Below 0 while it slows down.
    private readonly float _rate;
    private readonly ProjectileCircle? _circle;
    private readonly float _seconds;

    /// <summary>A straight way, or one that falls.</summary>
    /// <param name="start">Where it is before the step.</param>
    /// <param name="velocity">Its velocity before the step.</param>
    /// <param name="gravity">In metres per second squared.</param>
    /// <param name="seconds">The length of the step.</param>
    public ProjectileWay(Vector3 start, Vector3 velocity, float gravity, float seconds)
    {
        Vector3 fall = new(0, gravity * seconds, 0);
        _start = start;
        // Where it is after the step is exact, whatever the length of a step.
        _way = (velocity - (fall / 2)) * seconds;
        (_velocity, _velocityAfter) = (velocity, velocity - fall);
    }

    /// <summary>A straight way on which the speed changes.</summary>
    /// <param name="start">Where it is before the step.</param>
    /// <param name="forward">Its direction, or zero if it has none.</param>
    /// <param name="speed">Its speed before the step.</param>
    /// <param name="acceleration">How the speed changes, with a rate above 0.</param>
    /// <param name="seconds">The length of the step.</param>
    public ProjectileWay(Vector3 start, Vector3 forward, float speed, ProjectileAcceleration acceleration, float seconds)
    {
        _start = start;
        _way = forward * acceleration.GetMeters(speed, seconds, out float after);
        (_velocity, _velocityAfter) = (forward * speed, forward * after);
        (_forward, _rate) = (forward, MathF.CopySign(acceleration.Rate, acceleration.FinalSpeed - speed));
    }

    /// <summary>A piece of a circle.</summary>
    /// <param name="circle">The circle, with the angle before the step.</param>
    /// <param name="middle">The place before the step of the body that it goes around.</param>
    /// <param name="moved">How far that body has moved in the step.</param>
    /// <param name="seconds">The length of the step.</param>
    public ProjectileWay(in ProjectileCircle circle, Vector3 middle, Vector3 moved, float seconds)
    {
        (_circle, _start, _way, _seconds) = (circle, middle, moved, seconds);
        Pieces = Math.Max(1, (int)MathF.Ceiling(Math.Abs(circle.RadiansPerSecond) * seconds / LongestPiece));
    }

    /// <summary>In how many straight pieces it is looked at, all of them as long.</summary>
    public int Pieces { get; } = 1;

    public bool IsCircle => _circle is not null;

    public Vector3 GetPoint(float part)
    {
        Vector3 point = _start + (_way * part);
        return GetCircle(part) is { } circle ? circle.GetPoint(point) : point;
    }

    public Vector3 GetVelocity(float part)
    {
        if (GetCircle(part) is { } circle)
        {
            (float sin, float cos) = MathF.SinCos(circle.Angle);
            return (_way / _seconds) + circle.Turn(new Vector3(cos, 0, -sin) * (circle.Radius * circle.RadiansPerSecond));
        }
        if (_rate == 0 || part == 1)
        {
            return part == 1 ? _velocityAfter : Vector3.Lerp(_velocity, _velocityAfter, part);
        }
        // The square of the speed changes evenly with the way, until it has the final speed.
        float after = _velocityAfter.LengthSquared();
        float now = _velocity.LengthSquared() + (2 * _rate * part * _way.Length());
        return _forward * MathF.Sqrt(_rate > 0 ? Math.Min(now, after) : Math.Max(now, after));
    }

    /// <summary>The circle with the angle after a part of the step, or null for another way.</summary>
    public ProjectileCircle? GetCircle(float part) =>
        _circle is { } circle
            ? circle with { Angle = MathF.IEEERemainder(circle.Angle + (circle.RadiansPerSecond * _seconds * part), MathF.Tau) }
            : null;
}
