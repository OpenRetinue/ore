// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Simulation.State;

namespace Ore.Presentation.Labels;

/// <summary>Places boxes on the screen, such as the names of things on the ground, so that none is over another and none jumps while the camera moves.</summary>
/// <remarks>What is kept from frame to frame is how far a box is from its anchor, so a box goes along with its thing. A box that is shown stays as it is while
/// nobody is in its way, and only then the others look for a place. It places the boxes and draws nothing.</remarks>
public sealed class LabelPlacer
{
    // Below this, two boxes that touch do not count as one over the other.
    private const float Tolerance = 0.01f;

    // By how much of its height a place has to be nearer to the anchor for a box to go back there.
    private const float WorthMoving = 0.25f;

    private readonly LabelPlacerSettings _settings;
    private readonly List<Box> _boxes = [];
    private Dictionary<EntityId, Kept> _kept = [];
    private Dictionary<EntityId, Kept> _keptNext = [];
    private Work[] _work = [];
    private PlacedLabel[] _placed = [];
    private Vector2 _screen;

    /// <exception cref="ArgumentOutOfRangeException">A setting is negative or not a number.</exception>
    public LabelPlacer(LabelPlacerSettings? settings = null)
    {
        _settings = settings ?? new();
        ArgumentOutOfRangeException.ThrowIfNegative(_settings.MostShown, nameof(settings));
        foreach (float setting in (float[])[_settings.MostDistance, _settings.Gap, _settings.SettleSeconds, _settings.GlideSeconds])
        {
            if (!(setting >= 0))
            {
                throw new ArgumentOutOfRangeException(nameof(settings), setting, "It is 0 or more.");
            }
        }
    }

    /// <summary>Places the boxes of this frame. Call it once in each frame in which any are shown.</summary>
    /// <param name="requests">Whose boxes, the most important first. The order decides who gets a place that is free, and not who has to leave one.</param>
    /// <param name="screen">The size of the screen in pixels.</param>
    /// <param name="seconds">Since the last call.</param>
    /// <returns>One for each request, in the same order. It is written over by the next call.</returns>
    public ReadOnlySpan<PlacedLabel> Place(ReadOnlySpan<LabelRequest> requests, Vector2 screen, float seconds)
    {
        Begin(requests, screen);
        for (Turn turn = Turn.Pinned; turn <= Turn.New; turn++)
        {
            for (int index = 0; index < requests.Length && _boxes.Count < _settings.MostShown; index++)
            {
                if (_work[index].Turn == turn)
                {
                    TryPlace(requests, index);
                }
            }
        }
        GoBack(requests, seconds);
        WaitForPlace(requests, seconds);
        Finish(requests, seconds);
        return _placed.AsSpan(0, requests.Length);
    }

    /// <summary>Forgets where the boxes were, such as when all names are switched off or the camera cuts to another place.</summary>
    public void Clear() => _kept.Clear();

    private void Begin(ReadOnlySpan<LabelRequest> requests, Vector2 screen)
    {
        _screen = screen;
        _boxes.Clear();
        if (_work.Length < requests.Length)
        {
            int length = Math.Max(requests.Length, _work.Length * 2);
            (_work, _placed) = (new Work[length], new PlacedLabel[length]);
        }
        int claims = 0;
        for (int index = 0; index < requests.Length; index++)
        {
            ref readonly LabelRequest request = ref requests[index];
            bool isOnScreen = request.Anchor.X >= 0 && request.Anchor.Y >= 0 && request.Anchor.X <= screen.X && request.Anchor.Y <= screen.Y;
            Kept kept = isOnScreen ? _kept.GetValueOrDefault(request.Entity) : default;
            Turn turn = !isOnScreen ? Turn.None
                : request.IsPinned ? Turn.Pinned
                : kept.IsShown ? Turn.Shown
                : kept.Waited > 0 && kept.Waited >= _settings.SettleSeconds ? Turn.Waited
                : Turn.New;
            _work[index] = new() { Kept = kept, Turn = turn };
            claims += turn is Turn.Pinned or Turn.Shown or Turn.Waited ? 1 : 0;
        }
        for (int index = requests.Length - 1; index >= 0 && claims > _settings.MostShown; index--)
        {
            ref Work work = ref _work[index];
            if (work.Turn is Turn.Shown or Turn.Waited)
            {
                work.Turn = work.Kept.IsShown ? Turn.GivesWay : Turn.New;
                claims--;
            }
        }
    }

    private void TryPlace(ReadOnlySpan<LabelRequest> requests, int index)
    {
        ref readonly LabelRequest request = ref requests[index];
        ref Work work = ref _work[index];
        Vector2 offset = default;
        if (work.Kept.IsShown)
        {
            Vector2 before = work.Kept.Offset;
            offset = MoveInside(request, before);
            // At the edge of the screen it is held back at once.
            work.Kept.Drawn += offset - before;
            if (IsWithinReach(request, offset) && IsFree(request, index, offset, 0))
            {
                Take(request, index, offset);
                return;
            }
        }
        if (FindFree(request, index, offset, float.PositiveInfinity, out Vector2 found))
        {
            if (!work.Kept.IsShown)
            {
                work.Kept = new() { Drawn = found };
            }
            Take(request, index, found);
        }
    }

    private void Take(in LabelRequest request, int index, Vector2 offset)
    {
        ref Work work = ref _work[index];
        (work.IsShown, work.Kept.Offset, work.Box) = (true, offset, _boxes.Count);
        _boxes.Add(new(request, index, offset));
    }

    // Whoever stands away from their anchor goes nearer to it, once the place there has been free for a while.
    private void GoBack(ReadOnlySpan<LabelRequest> requests, float seconds)
    {
        for (int index = 0; index < requests.Length; index++)
        {
            ref readonly LabelRequest request = ref requests[index];
            ref Work work = ref _work[index];
            if (!work.IsShown)
            {
                continue;
            }
            float nearer = work.Kept.Offset.Length() - (WorthMoving * request.Size.Y);
            if (nearer <= 0 || !FindFree(request, index, default, nearer, out Vector2 found))
            {
                work.Kept.Waited = 0;
                continue;
            }
            work.Kept.Waited += seconds;
            if (work.Kept.Waited >= _settings.SettleSeconds)
            {
                (work.Kept.Waited, work.Kept.Offset) = (0, found);
                _boxes[work.Box] = new(request, index, found);
            }
        }
    }

    private void WaitForPlace(ReadOnlySpan<LabelRequest> requests, float seconds)
    {
        bool isBeforeShown = false;
        for (int index = requests.Length - 1; index >= 0; index--)
        {
            ref Work work = ref _work[index];
            if (work.IsShown)
            {
                isBeforeShown |= !requests[index].IsPinned;
                continue;
            }
            float waited = work.Kept.IsShown ? 0 : work.Kept.Waited;
            work.Kept = new() { Waited = isBeforeShown && _boxes.Count >= _settings.MostShown ? waited + seconds : 0 };
        }
    }

    private void Finish(ReadOnlySpan<LabelRequest> requests, float seconds)
    {
        float share = _settings.GlideSeconds > 0 ? 1 - MathF.Exp(-3 * seconds / _settings.GlideSeconds) : 1;
        _keptNext.Clear();
        for (int index = 0; index < requests.Length; index++)
        {
            ref readonly LabelRequest request = ref requests[index];
            ref Work work = ref _work[index];
            if (work.IsShown)
            {
                work.Kept.IsShown = true;
                Vector2 left = work.Kept.Offset - work.Kept.Drawn;
                work.Kept.Drawn = left.LengthSquared() < 0.25f ? work.Kept.Offset : work.Kept.Drawn + (left * share);
            }
            if (work.Turn != Turn.None)
            {
                _keptNext[request.Entity] = work.Kept;
            }
            _placed[index] = new(request.Entity, request.Anchor + work.Kept.Drawn - (request.Size / 2), request.Size, request.Anchor, work.IsShown, 0);
        }
        (_kept, _keptNext) = (_keptNext, _kept);
        for (int index = 0; index < requests.Length; index++)
        {
            if (!_work[index].IsShown && _work[index].Turn != Turn.None && FindNearestShown(requests, requests[index].Anchor) is >= 0 and var nearest)
            {
                _placed[nearest] = _placed[nearest] with { More = _placed[nearest].More + 1 };
            }
        }
    }

    private int FindNearestShown(ReadOnlySpan<LabelRequest> requests, Vector2 anchor)
    {
        (int nearest, float least) = (-1, float.PositiveInfinity);
        foreach (ref readonly Box box in CollectionsMarshal.AsSpan(_boxes))
        {
            float distance = Vector2.DistanceSquared(requests[box.Index].Anchor, anchor);
            if (distance < least)
            {
                (nearest, least) = (box.Index, distance);
            }
        }
        return nearest;
    }

    // The free place nearest to one, and nearer than the given pixels: that place, the anchor, or one that touches a box in the way.
    private bool FindFree(in LabelRequest request, int index, Vector2 near, float nearerThan, out Vector2 found)
    {
        (found, float least) = (default, nearerThan);
        Vector2 start = MoveInside(request, near);
        Consider(request, index, start, near, ref least, ref found);
        Consider(request, index, MoveInside(request, default), near, ref least, ref found);
        Vector2 half = (request.Size / 2) + new Vector2(_settings.Gap);
        foreach (ref readonly Box box in CollectionsMarshal.AsSpan(_boxes))
        {
            if (box.Index == index)
            {
                continue;
            }
            (Vector2 before, Vector2 after) = (box.Least - half - request.Anchor, box.Most + half - request.Anchor);
            Consider(request, index, start with { Y = before.Y }, near, ref least, ref found);
            Consider(request, index, start with { Y = after.Y }, near, ref least, ref found);
            Consider(request, index, start with { X = before.X }, near, ref least, ref found);
            Consider(request, index, start with { X = after.X }, near, ref least, ref found);
        }
        return least < nearerThan;
    }

    private void Consider(in LabelRequest request, int index, Vector2 offset, Vector2 near, ref float least, ref Vector2 found)
    {
        float distance = Vector2.Distance(offset, near);
        if (distance < least && IsWithinReach(request, offset) && IsFree(request, index, offset, _settings.Gap))
        {
            (least, found) = (distance, offset);
        }
    }

    private bool IsWithinReach(in LabelRequest request, Vector2 offset) =>
        offset.Length() <= _settings.MostDistance * request.Size.Y && Vector2.Distance(MoveInside(request, offset), offset) <= Tolerance;

    private bool IsFree(in LabelRequest request, int index, Vector2 offset, float gap)
    {
        Box own = new(request, index, offset);
        gap -= Tolerance;
        foreach (ref readonly Box box in CollectionsMarshal.AsSpan(_boxes))
        {
            if (box.Index != index && own.Least.X < box.Most.X + gap && box.Least.X < own.Most.X + gap && own.Least.Y < box.Most.Y + gap && box.Least.Y < own.Most.Y + gap)
            {
                return false;
            }
        }
        return true;
    }

    private Vector2 MoveInside(in LabelRequest request, Vector2 offset)
    {
        Vector2 half = request.Size / 2;
        return Vector2.Max(half, Vector2.Min(_screen - half, request.Anchor + offset)) - request.Anchor;
    }

    // Who looks for a place first.
    private enum Turn
    {
        None,
        Pinned,
        Shown,
        Waited,
        GivesWay,
        New,
    }

    private struct Kept
    {
        public bool IsShown;
        public Vector2 Offset;
        public Vector2 Drawn;

        // For a better place if it is shown, and for any if not.
        public float Waited;
    }

    private struct Work
    {
        public Kept Kept;
        public Turn Turn;
        public bool IsShown;
        public int Box;
    }

    private readonly record struct Box(int Index, Vector2 Least, Vector2 Most)
    {
        public Box(in LabelRequest request, int index, Vector2 offset)
            : this(index, request.Anchor + offset - (request.Size / 2), request.Anchor + offset + (request.Size / 2))
        {
        }
    }
}
