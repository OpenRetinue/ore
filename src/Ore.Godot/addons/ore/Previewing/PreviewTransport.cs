// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;

namespace Ore.Godot;

/// <summary>How somebody before the window of a <see cref="ScenePreview"/> goes through the seconds of its scene: whether it stands still, how fast it goes and what it repeats.</summary>
internal sealed class PreviewTransport
{
    private const double Slowest = 0.25;

    /// <param name="from">The second from which the scene was asked for.</param>
    /// <param name="to">The second up to which it was asked for, or null for its end.</param>
    public PreviewTransport(double from, double? to) => Range = (from, to);

    public bool IsPaused { get; set; }

    /// <summary>A share of the speed of the scene.</summary>
    public double Speed { get; private set; } = 1;

    /// <summary>What was asked for last on the command line or by an order. Without an end it goes to that of the scene.</summary>
    public (double From, double? To) Range { get; set; }

    /// <summary>What is repeated, or null for nothing.</summary>
    public (double From, double? To)? Loop { get; private set; }

    /// <summary>The first of two ends for a loop, while the second is still to be set.</summary>
    public double? FirstEnd { get; private set; }

    public void SlowDown() => Speed = Math.Max(Speed / 2, Slowest);

    public void SpeedUp() => Speed = Math.Min(Speed * 2, 1);

    public void TakeFullSpeed() => Speed = 1;

    /// <summary>Sets the first end of a loop, then the second one, and then ends the loop.</summary>
    public void SetLoopEnd(double second)
    {
        if (Loop is not null)
        {
            Loop = null;
        }
        else if (FirstEnd is not { } first)
        {
            FirstEnd = second;
        }
        else if (first != second)
        {
            (Loop, FirstEnd) = ((Math.Min(first, second), Math.Max(first, second)), null);
        }
    }

    /// <summary>Repeats the <see cref="Range"/>, or ends that.</summary>
    public void ToggleLoopOfRange() => (Loop, FirstEnd) = (Loop == Range ? null : Range, null);

    /// <summary>Gives the second at which it goes on.</summary>
    /// <param name="second">Where it is.</param>
    /// <param name="isOver">Whether nothing more comes there.</param>
    public double FindStart(double second, bool isOver) =>
        Loop is { } loop && (isOver || second >= loop.To - 1e-6) ? loop.From : isOver ? Range.From : second;

    /// <summary>Gives the second at which it stands still or begins its loop again, or null for the end of the scene.</summary>
    public double? FindEnd(double second)
    {
        double? end = (Loop ?? Range).To;
        return end > second + 1e-6 ? end : null;
    }
}
