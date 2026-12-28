// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Presentation.Bodies;

/// <summary>
/// Fits the clip of an action to the times of its rule, so that the mark of the clip, such as the moment in which a blade
/// lands, falls on the effect. All times are in seconds.
/// </summary>
/// <remarks>The clip waits at its mark while the action lasts. After that it is played faster if the recovery is shorter than
/// the rest of it, and never slower: whoever is done early stands ready until the recovery is over.</remarks>
public readonly record struct ActionTiming
{
    /// <param name="clipSeconds">The length of the clip.</param>
    /// <param name="mark">Where in the clip the effect is.</param>
    /// <param name="windUp">The time until the effect.</param>
    /// <param name="lasts">The time for which the action goes on after that.</param>
    /// <param name="recovery">The time from there to the end.</param>
    public ActionTiming(float clipSeconds, float mark, float windUp, float lasts, float recovery)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(clipSeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(mark);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(mark, clipSeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(windUp);
        ArgumentOutOfRangeException.ThrowIfNegative(lasts);
        ArgumentOutOfRangeException.ThrowIfNegative(recovery);
        float rest = clipSeconds - mark;
        Mark = mark;
        WindUp = windUp;
        Release = windUp + lasts;
        WindUpRate = windUp > 0 ? mark / windUp : 1;
        RecoveryRate = recovery > 0 ? MathF.Max(1, rest / recovery) : 1;
        End = Release + (rest / RecoveryRate);
        ClipSeconds = clipSeconds;
    }

    /// <summary>The length of the clip, in seconds.</summary>
    public float ClipSeconds { get; }

    /// <summary>Where in the clip the effect is, in seconds.</summary>
    public float Mark { get; }

    /// <summary>The seconds from the start of the action until its effect.</summary>
    public float WindUp { get; }

    /// <summary>When the clip goes on from its mark.</summary>
    public float Release { get; }

    /// <summary>When the clip is over, which can be before or after the end of the recovery.</summary>
    public float End { get; }

    /// <summary>How fast the clip is played until the mark, where 1 is its own speed.</summary>
    public float WindUpRate { get; }

    /// <summary>How fast the clip is played from the mark to its end.</summary>
    public float RecoveryRate { get; }

    /// <summary>How fast the clip is played at a time since the action began.</summary>
    public float GetRate(float elapsed) =>
        elapsed < WindUp ? WindUpRate : elapsed < Release || elapsed >= End ? 0 : RecoveryRate;

    /// <summary>Where the clip is at a time since the action began, such as for a body that comes into view or from a save.
    /// </summary>
    public float GetPosition(float elapsed) =>
        elapsed < WindUp ? MathF.Max(elapsed, 0) * WindUpRate
        : elapsed < Release ? Mark
        : MathF.Min(Mark + ((elapsed - Release) * RecoveryRate), ClipSeconds);
}
