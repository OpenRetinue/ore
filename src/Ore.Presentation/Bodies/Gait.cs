// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;

namespace Ore.Presentation.Bodies;

/// <summary>
/// The clips with which somebody goes, such as walking and running, blended and played so that their feet stay where they are
/// on the ground. All clips have to begin with the same foot.
/// </summary>
public sealed class Gait
{
    private readonly ImmutableArray<GaitClip> _clips;

    /// <param name="clips">From the slowest to the fastest.</param>
    /// <exception cref="ArgumentException">There is no clip, one has no speed or length, or one is not faster than the one
    /// before.</exception>
    public Gait(ImmutableArray<GaitClip> clips)
    {
        if (clips.IsDefaultOrEmpty)
        {
            throw new ArgumentException("A gait needs at least one clip.", nameof(clips));
        }
        float before = 0;
        foreach (GaitClip clip in clips)
        {
            if (!(clip.Speed > before) || !float.IsFinite(clip.Speed) || !(clip.Seconds > 0) || !float.IsFinite(clip.Seconds))
            {
                throw new ArgumentException(
                    $"{clip} needs a length, and a speed above {before} metres per second.", nameof(clips));
            }
            before = clip.Speed;
        }
        _clips = clips;
    }

    /// <param name="speed">How fast the body is drawn to go, in metres per second, forward or backward.</param>
    /// <param name="scale">How large the body is drawn, where 1 is the size of the model.</param>
    public GaitPace GetPace(float speed, float scale = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);
        float own = MathF.Abs(speed) / scale;
        int faster = 0;
        while (faster < _clips.Length - 1 && _clips[faster].Speed < own)
        {
            faster++;
        }
        GaitClip upper = _clips[faster];
        if (faster == 0 || own >= upper.Speed)
        {
            return new GaitPace(faster, faster, 0, own / upper.Stride);
        }
        GaitClip lower = _clips[faster - 1];
        float share = (own - lower.Speed) / (upper.Speed - lower.Speed);
        // A blended foot goes as far in a cycle as the blend of both strides. The blended speed times the blended length is
        // another distance, with which the feet slide.
        return new GaitPace(faster - 1, faster, share, own / float.Lerp(lower.Stride, upper.Stride, share));
    }
}
