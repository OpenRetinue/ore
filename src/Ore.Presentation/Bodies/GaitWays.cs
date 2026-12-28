// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Presentation.Bodies;

/// <summary>To which side of the body a clip of walking goes.</summary>
public enum GaitSide
{
    /// <summary>The way that the body faces, with all the clips of its <see cref="Gait"/>.</summary>
    Forward,
    /// <summary>Backward.</summary>
    Back,
    /// <summary>To its left.</summary>
    Left,
    /// <summary>To its right.</summary>
    Right,
}

/// <summary>How the clips show somebody who goes elsewhere than they face.</summary>
/// <param name="Side">Whose clip is played.</param>
/// <param name="IsReversed">Whether it is played in reverse.</param>
/// <param name="RestRadians">The angle from where the clip then goes to where the body goes, to the left above 0.</param>
public readonly record struct GaitWay(GaitSide Side, bool IsReversed, float RestRadians);

/// <summary>Chooses the clip for somebody who goes elsewhere than they face, of those that a stance has.</summary>
/// <param name="back">The clip of walking backward, or null, and then the gait is played in reverse.</param>
/// <param name="left">The clip of walking to the left, or null, and then that to the right is played in reverse if there is one.</param>
/// <param name="right">The clip of walking to the right, or null, and then that to the left is played in reverse if there is one.</param>
public sealed class GaitWays(GaitClip? back, GaitClip? left, GaitClip? right)
{
    // In radians. Another clip has to fit better by this much, so that none changes to and fro.
    private const float Margin = 0.35f;

    /// <param name="wayRadians">The angle from the facing to the way, as in <see cref="BodyReading.WayAngle"/>.</param>
    /// <param name="before">What was found last, or null if the body went as it faced.</param>
    public GaitWay Find(float wayRadians, GaitWay? before = null)
    {
        GaitWay best = default;
        float least = float.PositiveInfinity;
        Try(new(GaitSide.Forward, false, 0));
        Try(back is null ? new(GaitSide.Forward, true, MathF.PI) : new(GaitSide.Back, false, MathF.PI));
        if ((left ?? right) is not null)
        {
            Try(left is null ? new(GaitSide.Right, true, MathF.PI / 2) : new(GaitSide.Left, false, MathF.PI / 2));
            Try(right is null ? new(GaitSide.Left, true, -MathF.PI / 2) : new(GaitSide.Right, false, -MathF.PI / 2));
        }
        return best;

        // The rest is where the clip goes, until it has been compared.
        void Try(GaitWay way)
        {
            float rest = MathF.IEEERemainder(wayRadians - way.RestRadians, MathF.Tau);
            float off = MathF.Abs(rest) - (before is { } last && last.Side == way.Side && last.IsReversed == way.IsReversed ? Margin : 0);
            if (off < least)
            {
                (best, least) = (way with { RestRadians = rest }, off);
            }
        }
    }

    /// <summary>Finds how fast the clips go on, below 0 for in reverse.</summary>
    /// <param name="way">From <see cref="Find"/>.</param>
    /// <param name="forward">The pace of the gait at this speed.</param>
    /// <param name="speed">How fast the body is drawn to go, in metres per second.</param>
    /// <param name="scale">How large the body is drawn, where 1 is the size of the model.</param>
    public float GetCyclesPerSecond(in GaitWay way, in GaitPace forward, float speed, float scale = 1)
    {
        GaitClip? own = way.Side switch
        {
            GaitSide.Back => back,
            GaitSide.Left => left,
            GaitSide.Right => right,
            _ => null,
        };
        float cycles = own is { } clip ? speed / scale / clip.Stride : forward.CyclesPerSecond;
        return way.IsReversed ? -cycles : cycles;
    }
}
