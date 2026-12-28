// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation;
using Ore.Simulation.Things;

namespace Ore.Presentation.Cameras;

/// <summary>Turns and moves the camera a little to and fro for each <see cref="CameraShaken"/>, until its seconds are over. Several add up.</summary>
/// <remarks>What turns the camera looks the same from near and far, and what moves it shifts most what is near. Walls do not stop it. Lay it on last, so that nothing
/// starts from a view that shakes. A save does not hold it.</remarks>
public sealed class CameraShakes : IDisposable
{
    private readonly List<(CameraShaken Shake, float Elapsed, float Phase)> _shakes = [];
    private IDisposable? _listening;
    private int _count;
    private float _strength = 1;

    /// <summary>How strong all shakes are, from 0 for none to 1, such as from a setting of the player.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is not from 0 to 1.</exception>
    public float Strength
    {
        get => _strength;
        set => _strength = value is >= 0 and <= 1 ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "It is from 0 to 1.");
    }

    /// <summary>By how many degrees all shakes together turn the camera around each axis at most, at a <see cref="Strength"/> of 1.</summary>
    public float MostDegrees { get; set; } = 10;

    /// <summary>By how many metres all shakes together move the camera at most, at a <see cref="Strength"/> of 1.</summary>
    public float MostMetres { get; set; } = 0.5f;

    /// <summary>From where the distance of a shake is measured that does not say so itself.</summary>
    public ShakeDistance MeasuredFrom { get; set; }

    /// <summary>Listens for what shakes the camera in a world, in place of the one before, until <see cref="Dispose"/>.</summary>
    public void Attach(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        Dispose();
        _listening = world.Events.Listen<CameraShaken>(happened => Add(happened.Event));
    }

    /// <summary>Begins to shake, also for what is no event of a world.</summary>
    public void Add(in CameraShaken shake) => _shakes.Add((shake, 0, _count++));

    /// <summary>Gives where the camera is and how it is turned for this picture. Call it once for each picture.</summary>
    /// <param name="position">Where the camera is.</param>
    /// <param name="orientation">How it is turned without shaking.</param>
    /// <param name="seconds">Since the last call.</param>
    /// <param name="focus">Where <see cref="ShakeDistance.Focus"/> is. Without it the camera takes its place.</param>
    public (Vector3 Position, Quaternion Orientation) Shake(Vector3 position, Quaternion orientation, float seconds, Vector3? focus = null)
    {
        Vector3 degrees = default, metres = default;
        for (int index = _shakes.Count - 1; index >= 0; index--)
        {
            (CameraShaken shake, float elapsed, float phase) = _shakes[index];
            elapsed += seconds;
            if (elapsed >= shake.Seconds)
            {
                _shakes.RemoveAt(index);
                continue;
            }
            _shakes[index] = (shake, elapsed, phase);
            Vector3 viewer = (shake.MeasuredFrom ?? MeasuredFrom) == ShakeDistance.Focus ? focus ?? position : position;
            float felt = StrengthAfter(elapsed / shake.Seconds, shake.Swells) * ShareAt(viewer, shake);
            Vector3 swing = new(Swing(elapsed, phase, 0), Swing(elapsed, phase, 1), Swing(elapsed, phase, 2));
            degrees += shake.Strength * felt * swing * new Vector3(1, 1, 0.5f);
            Vector3 way = felt * swing * shake.Move;
            metres += shake.Axes == ShakeAxes.World ? way : Vector3.Transform(way * new Vector3(1, 1, -1), orientation);
        }
        degrees *= Strength * ShareWithin(MostDegrees, Math.Max(Math.Abs(degrees.X), Math.Max(Math.Abs(degrees.Y), Math.Abs(degrees.Z))));
        metres *= Strength * ShareWithin(MostMetres, metres.Length());
        return (position + metres, degrees == default ? orientation : orientation * Quaternion.CreateFromYawPitchRoll(
            float.DegreesToRadians(degrees.X), float.DegreesToRadians(degrees.Y), float.DegreesToRadians(degrees.Z)));
    }

    private static float StrengthAfter(float share, int? swells)
    {
        if (swells is not { } count)
        {
            return (1 - share) * (1 - share);
        }
        (float whole, float part) = (MathF.Floor(share * count), share * count % 1);
        float swell = MathF.Sin(MathF.PI * part);
        return (count - whole) / count * swell * swell;
    }

    private static float ShareAt(Vector3 viewer, in CameraShaken shake) => shake is { Point: { } from, Reach: { } reach }
        ? Math.Clamp((reach - Vector3.Distance(from, viewer)) / (reach - shake.InnerReach), 0, 1)
        : 1;

    private static float ShareWithin(float most, float size) => size > most ? most / size : 1;

    /// <summary>Stops shaking and listening.</summary>
    public void Dispose()
    {
        _listening?.Dispose();
        _listening = null;
        _shakes.Clear();
    }

    // Two swings whose times have no common measure, so that it does not look like a pendulum. From -1 to 1.
    private static float Swing(float elapsed, float phase, int axis) =>
        (0.6f * MathF.Sin((elapsed * (47 + (7 * axis))) + (phase * 2.4f) + axis + 1)) + (0.4f * MathF.Sin((elapsed * (83 - (11 * axis))) + (phase * 4.1f) + (2 * axis)));
}
