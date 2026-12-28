// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Narrative.Scenes;
using Ore.Simulation;

namespace Ore.Presentation.Scenes;

/// <summary>Works out where a camera is on its way from one pose to another.</summary>
internal static class ShotPath
{
    private const int SamplesBetween = 16;

    // Where the author gives the times a camera can be slow, and its speed must not show from one sample to the next.
    private const int SamplesBetweenTimes = 128;

    // In metres and radians. The angle between two turns that are the same comes out as up to a thousandth.
    private const float LeastWay = 2e-3f;

    /// <summary>The pose at a share of the way from the first pose to the last: on a line between two, and otherwise on a smooth curve through all.</summary>
    public static ShotPose At(IReadOnlyList<ShotPose> poses, float share)
    {
        if (poses.Count == 2)
        {
            return new(
                Vector3.Lerp(poses[0].Position, poses[1].Position, share),
                Quaternion.Slerp(poses[0].Orientation, poses[1].Orientation, share),
                float.Lerp(poses[0].FieldOfView, poses[1].FieldOfView, share));
        }
        Quaternion[] turns = Align(poses);
        float[] ends = Measure(poses, turns, SamplesBetween, isTimed: false);
        return PoseAt(poses, turns, ends, share, SamplesBetween, isTimed: false);
    }

    /// <summary>The pose at a share of the time, on a smooth curve through all poses.</summary>
    /// <param name="poses">Three or more.</param>
    /// <param name="shares">At which share of the time each is reached, from 0 to 1. For one with null the length of the way between its neighbours says.</param>
    /// <param name="easing">Whether it begins or ends at rest.</param>
    /// <param name="time">The share of the time.</param>
    public static ShotPose At(IReadOnlyList<ShotPose> poses, IReadOnlyList<float?> shares, Easing easing, float time)
    {
        Quaternion[] turns = Align(poses);
        float[] ends = Measure(poses, turns, SamplesBetweenTimes, isTimed: true);
        float length = ends[^1];
        if (length <= 0)
        {
            return poses[^1];
        }
        float[] ways = [0, .. Enumerable.Range(1, poses.Count - 1).Select(index => ends[(index * SamplesBetweenTimes) - 1] / length)];
        return PoseAt(poses, turns, ends, WayAfter(Fill(shares, ways), ways, easing, Math.Clamp(time, 0, 1)), SamplesBetweenTimes, isTimed: true);
    }

    private static float[] Fill(IReadOnlyList<float?> shares, float[] ways)
    {
        float[] times = new float[ways.Length];
        int before = 0;
        for (int index = 1; index < times.Length; index++)
        {
            if (shares[index] is not { } share)
            {
                continue;
            }
            times[index] = share;
            float way = ways[index] - ways[before];
            for (int between = before + 1; between < index; between++)
            {
                float part = way > 0 ? (ways[between] - ways[before]) / way : (between - before) / (float)(index - before);
                times[between] = float.Lerp(times[before], share, part);
            }
            before = index;
        }
        return times;
    }

    // A cubic between each two times that never turns back and has no kink, after Fritsch and Butland (1984).
    private static float WayAfter(float[] times, float[] ways, Easing easing, float time)
    {
        int index = 0;
        while (index < times.Length - 2 && time >= times[index + 1])
        {
            index++;
        }
        float seconds = times[index + 1] - times[index];
        if (seconds <= 0)
        {
            return ways[index + 1];
        }
        float part = (time - times[index]) / seconds;
        float way = ways[index + 1] - ways[index];
        float leaves = PaceAt(index) * seconds;
        float arrives = PaceAt(index + 1) * seconds;
        return ways[index] + (part * (leaves + (part * ((3 * way) - (2 * leaves) - arrives + (part * (leaves + arrives - (2 * way)))))));

        float PaceAt(int at)
        {
            if (at == 0)
            {
                return easing is Easing.In or Easing.InOut ? 0 : PaceBefore(1);
            }
            if (at == times.Length - 1)
            {
                return easing is Easing.Out or Easing.InOut ? 0 : PaceBefore(at);
            }
            (float one, float two) = (PaceBefore(at), PaceBefore(at + 1));
            if (one <= 0 || two <= 0)
            {
                return 0;
            }
            (float before, float after) = (times[at] - times[at - 1], times[at + 1] - times[at]);
            return 3 * (before + after) / ((((2 * after) + before) / one) + ((after + (2 * before)) / two));
        }

        float PaceBefore(int at) => times[at] > times[at - 1] ? (ways[at] - ways[at - 1]) / (times[at] - times[at - 1]) : 0;
    }

    private static ShotPose PoseAt(IReadOnlyList<ShotPose> poses, Quaternion[] turns, float[] ends, float share, int samples, bool isTimed)
    {
        (int index, float part) = Find(ends, share, samples);
        return new(
            PositionAt(poses, index, part, isTimed),
            Turn(Turn(turns[index], turns[index + 1], part), Turn(HandleAt(turns, index), HandleAt(turns, index + 1), part), 2 * part * (1 - part)),
            float.Lerp(poses[index].FieldOfView, poses[index + 1].FieldOfView, part));
    }

    // By length, or the speed would jump where the points lie unevenly. A turn counts as a way too, of a metre for each radian, or one on the spot would take no time.
    // So does a zoom, but only where the camera does nothing else.
    private static float[] Measure(IReadOnlyList<ShotPose> poses, Quaternion[] turns, int samples, bool isTimed)
    {
        float[] ends = new float[(poses.Count - 1) * samples];
        float length = 0;
        Vector3 before = poses[0].Position;
        for (int sample = 0; sample < ends.Length; sample++)
        {
            int index = sample / samples;
            if (Vector3.Distance(poses[index].Position, poses[index + 1].Position) < LeastWay && AngleBetween(turns[index], turns[index + 1]) < LeastWay)
            {
                ends[sample] = length += float.DegreesToRadians(MathF.Abs(poses[index + 1].FieldOfView - poses[index].FieldOfView)) / samples;
                continue;
            }
            Vector3 position = PositionAt(poses, index, ((sample % samples) + 1f) / samples, isTimed);
            length += Vector3.Distance(before, position) + (AngleBetween(turns[index], turns[index + 1]) / samples);
            (ends[sample], before) = (length, position);
        }
        return ends;
    }

    private static (int Index, float Part) Find(float[] ends, float share, int samples)
    {
        float gone = share * ends[^1];
        int at = Array.FindIndex(ends, end => end >= gone);
        if (at < 0)
        {
            return ((ends.Length / samples) - 1, 1);
        }
        float start = at == 0 ? 0 : ends[at - 1];
        float inSample = ends[at] > start ? (gone - start) / (ends[at] - start) : 0;
        return (at / samples, ((at % samples) + inSample) / samples);
    }

    private static Vector3 PositionAt(IReadOnlyList<ShotPose> poses, int index, float part, bool isTimed)
    {
        Vector3 one = poses[index].Position;
        Vector3 two = poses[index + 1].Position;
        Vector3 leaves = SlopeAt(poses, index, isTimed);
        Vector3 arrives = SlopeAt(poses, index + 1, isTimed);
        Vector3 squared = (3 * (two - one)) - (2 * leaves) - arrives;
        Vector3 cubed = (2 * (one - two)) + leaves + arrives;
        return one + (part * (leaves + (part * (squared + (part * cubed)))));
    }

    // That of a Catmull-Rom curve, with the first and the last point doubled. Where the camera only turns it is none, or the camera would swing out and back.
    // With times it is no steeper than twice the way to the nearer neighbour, or between that one and a far one the camera would go back a little.
    private static Vector3 SlopeAt(IReadOnlyList<ShotPose> poses, int index, bool isTimed)
    {
        Vector3 here = poses[index].Position;
        Vector3 before = poses[Math.Max(index - 1, 0)].Position;
        Vector3 after = poses[Math.Min(index + 1, poses.Count - 1)].Position;
        bool isBetween = index > 0 && index < poses.Count - 1;
        if (isBetween && (here == before || here == after))
        {
            return Vector3.Zero;
        }
        Vector3 slope = (after - before) / 2;
        float most = isTimed && isBetween ? 2 * MathF.Min(Vector3.Distance(here, before), Vector3.Distance(here, after)) : float.PositiveInfinity;
        return slope.Length() > most ? Vector3.Normalize(slope) * most : slope;
    }

    // The handle of a spherical cubic (squad), so that the view turns through a point without a corner.
    private static Quaternion HandleAt(Quaternion[] turns, int index)
    {
        if (index == 0 || index == turns.Length - 1)
        {
            return turns[index];
        }
        Quaternion back = Quaternion.Conjugate(turns[index]);
        Vector3 sum = Log(back * turns[index + 1]) + Log(back * turns[index - 1]);
        return turns[index] * Exp(sum / -4);
    }

    // Quaternion.Slerp takes the shorter way each time, so the handles of a wide turn would change sides in the middle of it.
    private static Quaternion Turn(Quaternion one, Quaternion two, float part)
    {
        float angle = MathF.Acos(Math.Clamp(Quaternion.Dot(one, two), -1, 1));
        float sine = MathF.Sin(angle);
        return sine < 1e-4f
            ? Quaternion.Normalize(Quaternion.Add(one * (1 - part), two * part))
            : Quaternion.Normalize(Quaternion.Add(one * (MathF.Sin((1 - part) * angle) / sine), two * (MathF.Sin(part * angle) / sine)));
    }

    // Of the two quaternions of each orientation the one on the side of that before, so that the view turns the shorter way.
    private static Quaternion[] Align(IReadOnlyList<ShotPose> poses)
    {
        Quaternion[] turns = [.. poses.Select(static pose => pose.Orientation)];
        for (int index = 1; index < turns.Length; index++)
        {
            if (Quaternion.Dot(turns[index - 1], turns[index]) < 0)
            {
                turns[index] = Quaternion.Negate(turns[index]);
            }
        }
        return turns;
    }

    private static float AngleBetween(Quaternion one, Quaternion two) => 2 * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(one, two)), 0, 1));

    private static Vector3 Log(Quaternion turn)
    {
        Vector3 axis = new(turn.X, turn.Y, turn.Z);
        float sine = axis.Length();
        return sine < 1e-6f ? axis : axis * (MathF.Atan2(sine, turn.W) / sine);
    }

    private static Quaternion Exp(Vector3 half)
    {
        float angle = half.Length();
        return angle < 1e-6f ? Quaternion.Normalize(new(half, 1)) : new(half * (MathF.Sin(angle) / angle), MathF.Cos(angle));
    }
}
