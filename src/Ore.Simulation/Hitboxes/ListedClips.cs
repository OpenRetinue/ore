// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Ore.Physics;

namespace Ore.Simulation.Hitboxes;

/// <summary>Finds the box of a clip at a moment, and notes the clips that were asked for and are not there. All worlds of a game share it.</summary>
internal sealed class ListedClips(ClipHitboxes hitboxes) : IClipLengths
{
    private readonly ConcurrentDictionary<string, bool> _missing = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _untold = [];

    public ClipHitboxes Hitboxes { get; } = hitboxes;

    /// <inheritdoc/>
    public float? GetSeconds(string clip)
    {
        if (Hitboxes.Clips.TryGetValue(clip, out HitboxClip? found))
        {
            return found.Seconds;
        }
        NoteMissing(clip);
        return null;
    }

    /// <summary>Takes a clip that is missing and that nobody was told of yet.</summary>
    public bool TryTakeUntold([NotNullWhen(true)] out string? clip) => _untold.TryDequeue(out clip);

    /// <returns>Whether the clip has boxes.</returns>
    public bool TryFindBox(in ClipMoment moment, float scale, out Hitbox box)
    {
        box = default;
        if (!Hitboxes.Clips.TryGetValue(moment.Clip, out HitboxClip? clip))
        {
            NoteMissing(moment.Clip);
            return false;
        }
        IReadOnlyList<HitboxMoment> boxes = clip.Boxes;
        if (boxes.Count == 0)
        {
            return false;
        }
        float share = moment.Seconds / clip.Seconds;
        share = moment.Repeats ? share - MathF.Floor(share) : share;
        int next = 0;
        while (next < boxes.Count && boxes[next].At <= share)
        {
            next++;
        }
        HitboxMoment from = boxes[Math.Max(next - 1, 0)];
        HitboxMoment to = boxes[Math.Min(next, boxes.Count - 1)];
        box = Blend(from, to, ReferenceEquals(from, to) ? 0 : (share - from.At) / (to.At - from.At), scale);
        return true;
    }

    /// <summary>What all boxes can touch around the place of their owner, however they face. A blend of two boxes stays within what both can touch.</summary>
    /// <param name="scale">As in <see cref="ScaledClipHitboxes.Scale"/>.</param>
    /// <param name="ball">The radius of the ball around the middle of each, or 0.</param>
    /// <param name="reach">Is widened by them.</param>
    public void AddReach(float scale, float ball, ref BoundingBox reach)
    {
        foreach (HitboxClip clip in Hitboxes.Clips.Values)
        {
            foreach (HitboxMoment moment in clip.Boxes)
            {
                BoundingBox bounds = Blend(moment, moment, 0, scale).GetBounds(Vector3.Zero, ball);
                reach = new(Vector3.Min(reach.Min, bounds.Min), Vector3.Max(reach.Max, bounds.Max));
            }
        }
    }

    [NoAllocation]
    private static Hitbox Blend(HitboxMoment from, HitboxMoment to, float share, float scale)
    {
        (BodyOffset first, BodyOffset second) = (from.Offset ?? default, to.Offset ?? default);
        return new Hitbox(Vector3.Lerp(from.Size, to.Size, share) * scale)
        {
            Offset = new BodyOffset
            {
                Ahead = float.Lerp(first.Ahead, second.Ahead, share) * scale,
                Right = float.Lerp(first.Right, second.Right, share) * scale,
                Up = float.Lerp(first.Up, second.Up, share) * scale,
            },
        };
    }

    private void NoteMissing(string clip)
    {
        if (_missing.TryAdd(clip, true))
        {
            _untold.Enqueue(clip);
        }
    }
}
