// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Regions;

/// <summary>
/// Decides from its sources, such as the members of a party, which areas are loaded and which are let go.
/// From the area that a source stands in, reach goes on through each link whose point the source reaches, so ground that is
/// near but not joined, such as a ledge above or the other side of a wall, is not reached. An area is let go only after it has been beyond <see cref="InterestSettings.Kept"/>
/// for <see cref="InterestSettings.KeptSeconds"/>, and only when the host says that nothing in it needs it.
/// </summary>
/// <remarks>The area that a source stands in is always reached, so a source never leaves its own reach. While any source stands
/// on no known area, such as while its ground is on its way, nothing is let go, since what it would keep is not known.</remarks>
internal sealed class AreaInterest
{
    private sealed class Source(int number)
    {
        public readonly int Number = number;
        public SourceRank Rank;
        public Vector3 Position;
        public int Area;
        public Vector3 CheckedAt;
        public int CheckedArea = int.MinValue;
    }

    private readonly InterestSettings _settings;
    private readonly Dictionary<int, Source> _sources = [];
    private readonly HashSet<int> _inReach = [];
    private readonly HashSet<int> _kept = [];
    private readonly HashSet<int> _loaded = [];
    private readonly Dictionary<int, double> _beyondSince = [];
    private readonly Queue<int> _pending = new();
    private readonly HashSet<int> _visited = [];
    private readonly HashSet<int> _reached = [];
    private bool _changed = true;

    // Each two areas that are never there at once, and what is worked out about them.
    private readonly IReadOnlyList<(int One, int Other)> _apart;
    private readonly float _changeBeyondMeters;
    private readonly HashSet<int> _expected = [];
    private readonly HashSet<int> _givingWay = [];
    private readonly Dictionary<int, int> _waitsFor = [];
    private readonly List<Source> _inOrder = [];
    private readonly Dictionary<int, Way> _waysLoaded = [];
    private readonly Dictionary<int, Way> _waysKept = [];
    private readonly int[] _preferred;

    /// <summary>How a source reaches an area.</summary>
    /// <param name="Links">Through how many links.</param>
    /// <param name="First">The neighbour of its own area through which it goes.</param>
    /// <param name="Entry">The point of the last link.</param>
    private readonly record struct Way(int Links, int First, Vector3 Entry);

    /// <param name="settings">How far sources reach.</param>
    /// <param name="apart">Each two areas that are never there at once.</param>
    /// <param name="changeBeyondMeters">How far beyond a link a source is before one of two such areas takes the place of the other.</param>
    /// <exception cref="ArgumentException">A shape is negative, or what is loaded does not lie within what is kept.</exception>
    public AreaInterest(InterestSettings settings, IReadOnlyList<(int One, int Other)>? apart = null, float changeBeyondMeters = 0)
    {
        _apart = apart ?? [];
        _preferred = new int[_apart.Count];
        _changeBeyondMeters = changeBeyondMeters;
        if (!settings.AreValid)
        {
            throw new ArgumentException($"{settings} needs Loaded within Kept, neither of them negative.", nameof(settings));
        }
        _settings = settings;
    }

    /// <summary>The areas that should be loaded. Those that are not yet are to be asked for.</summary>
    public IReadOnlySet<int> InReach => _inReach;

    internal HashSet<int> InReachSet => _inReach;

    /// <summary>The areas that are not let go. A load on its way to an area outside them can be cancelled.</summary>
    public IReadOnlySet<int> Kept => _kept;

    /// <summary>Whether every source stands on a known area.</summary>
    public bool IsKnown { get; private set; } = true;

    /// <summary>Adds a source, or tells where it is now.</summary>
    /// <param name="source">Any number that names it.</param>
    /// <param name="position">Where it is.</param>
    /// <param name="area">The area it stands in, or -1 when it stands on no area that is loaded.</param>
    /// <param name="rank">Whose reach counts first where two areas are never there at once.</param>
    public void SetSource(int source, Vector3 position, int area, SourceRank rank = SourceRank.Follows)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(area, -1);
        if (!_sources.TryGetValue(source, out Source? known))
        {
            known = new Source(source);
            _sources.Add(source, known);
            _changed = true;
        }
        known.Position = position;
        known.Area = area;
        _changed |= known.Rank != rank;
        known.Rank = rank;
    }

    /// <summary>Takes a source away, so that what only it needs falls out of reach in the next <see cref="Update"/>. One that is not there changes nothing.</summary>
    public void RemoveSource(int source) => _changed |= _sources.Remove(source);

    /// <summary>Tells that an area is about to be loaded again after a load. It counts as there where another one is apart from it.</summary>
    public void Expect(int area) => _expected.Add(area);

    private bool IsThere(int area) => _loaded.Contains(area) || _expected.Contains(area);

    /// <summary>The area that has to go before another one that is wanted can come.</summary>
    public bool TryGetWaitsFor(int area, out int other) => _waitsFor.TryGetValue(area, out other);

    /// <summary>Tells that an area is loaded now.</summary>
    public void MarkLoaded(int area, double now)
    {
        _expected.Remove(area);
        if (_loaded.Add(area))
        {
            _changed = true;
            if (!_kept.Contains(area))
            {
                _beyondSince.TryAdd(area, now);
            }
        }
    }

    /// <summary>Tells that an area is loaded again after a load, with since when it was beyond reach then, or null if it was kept.</summary>
    internal void MarkLoaded(int area, double now, double? beyondSince)
    {
        _expected.Remove(area);
        if (beyondSince is not { } since)
        {
            _loaded.Add(area);
            _changed = true;
            return;
        }
        MarkLoaded(area, now);
        _beyondSince[area] = since;
    }

    /// <summary>Tells that an area was let go another way, such as at the end of a journey.</summary>
    [NoAllocation]
    public void MarkLetGo(int area)
    {
        _loaded.Remove(area);
        _beyondSince.Remove(area);
        // Another one waits for that.
        _changed |= _givingWay.Remove(area);
    }

    /// <summary>Since when a loaded area has been beyond <see cref="InterestSettings.Kept"/>, if it is.</summary>
    internal bool TryGetBeyondSince(int area, out double since) => _beyondSince.TryGetValue(area, out since);

    /// <summary>Works the reach out again if a source has moved far enough or into another area, or something changed.</summary>
    /// <exception cref="ArgumentException">A source stands in an area that <paramref name="areas"/> does not have.</exception>
    public void Update(IJoinedAreas areas, double now)
    {
        ArgumentNullException.ThrowIfNull(areas);
        if (!HasMoved())
        {
            return;
        }
        _changed = false;
        bool known = true;
        foreach (Source source in _sources.Values)
        {
            source.CheckedAt = Snap(source.Position);
            source.CheckedArea = source.Area;
            known &= source.Area >= 0;
        }
        IsKnown = known;
        _inReach.Clear();
        if (known)
        {
            _kept.Clear();
        }
        else
        {
            // Asked again in the next update, until the ground of every source is there.
            _changed = true;
        }
        foreach (Source source in _sources.Values)
        {
            if (source.Area < 0)
            {
                continue;
            }
            if (source.Area >= areas.Count)
            {
                throw new ArgumentException($"A source stands in area {source.Area} of {areas.Count}.", nameof(areas));
            }
            Walk(areas, source, _settings.Loaded, _inReach);
            Walk(areas, source, _settings.Kept, _kept);
        }
        if (_apart.Count > 0)
        {
            ChooseAmongApart(areas);
        }
        foreach (int area in _loaded)
        {
            if (_kept.Contains(area))
            {
                _beyondSince.Remove(area);
            }
            else
            {
                _beyondSince.TryAdd(area, now);
            }
        }
    }

    /// <summary>
    /// Finds a loaded area that has been beyond reach long enough and that nothing needs, and counts it as let go. Call it until
    /// it says no, or once in a frame to spread the cost of letting go.
    /// </summary>
    /// <param name="now">The time, in seconds, on the same clock as <see cref="MarkLoaded(int, double)"/> and <see cref="Update"/>.</param>
    /// <param name="isNeeded">Whether something in the area still needs it, such as a scene that plays there.</param>
    /// <param name="area">The area to let go.</param>
    public bool TryLetGo(double now, Predicate<int> isNeeded, out int area)
    {
        ArgumentNullException.ThrowIfNull(isNeeded);
        return TryLetGo(now, isNeeded, static (area, isNeeded) => isNeeded(area), out area);
    }

    /// <inheritdoc cref="TryLetGo(double, Predicate{int}, out int)"/>
    /// <param name="now">The time, in seconds, on the same clock as <see cref="MarkLoaded(int, double)"/> and <see cref="Update"/>.</param>
    /// <param name="state">What <paramref name="isNeeded"/> is given, so that it needs to capture nothing.</param>
    /// <param name="isNeeded">Whether something in the area still needs it, such as a scene that plays there.</param>
    /// <param name="area">The area to let go.</param>
    [NoAllocation]
    public bool TryLetGo<TState>(double now, TState state, Func<int, TState, bool> isNeeded, out int area)
    {
        ArgumentNullException.ThrowIfNull(isNeeded);
        area = -1;
        if (!IsKnown)
        {
            return false;
        }
        double longest = double.PositiveInfinity;
        foreach ((int beyond, double since) in _beyondSince)
        {
            if ((now - since >= _settings.KeptSeconds || _givingWay.Contains(beyond)) && (since < longest || (since == longest && beyond < area)) && !isNeeded(beyond, state))
            {
                (area, longest) = (beyond, since);
            }
        }
        if (area < 0)
        {
            return false;
        }
        MarkLetGo(area);
        return true;
    }

    private bool HasMoved()
    {
        if (_changed)
        {
            return true;
        }
        foreach (Source source in _sources.Values)
        {
            if (source.Area != source.CheckedArea || Snap(source.Position) != source.CheckedAt)
            {
                return true;
            }
        }
        return false;
    }

    // Reach is worked out from the middle of the square of RecheckDistance that a source stands in, so that it depends on where the
    // sources are and not on where they were, as after a load.
    private Vector3 Snap(Vector3 position)
    {
        float size = _settings.RecheckDistance;
        return size > 0 ? new Vector3(MathF.Round(position.X / size) * size, position.Y, MathF.Round(position.Z / size) * size) : position;
    }

    // Of two areas that are never there at once, the one in which a source stands is there. Otherwise the first source that reaches one of them decides, by the order of their
    // ranks. The one that is there already goes first, and only then does the other come.
    private void ChooseAmongApart(IJoinedAreas areas)
    {
        _waitsFor.Clear();
        _givingWay.Clear();
        _inOrder.Clear();
        foreach (Source source in _sources.Values)
        {
            if (source.Area >= 0)
            {
                _inOrder.Add(source);
            }
        }
        _inOrder.Sort(static (one, other) => one.Rank != other.Rank ? one.Rank.CompareTo(other.Rank) : one.Number.CompareTo(other.Number));
        Array.Fill(_preferred, -1);
        foreach (Source source in _inOrder)
        {
            FindWays(areas, source, _settings.Loaded, _waysLoaded);
            FindWays(areas, source, _settings.Kept, _waysKept);
            for (int pair = 0; pair < _preferred.Length; pair++)
            {
                if (_preferred[pair] < 0)
                {
                    _preferred[pair] = Prefer(areas, source, _apart[pair].One, _apart[pair].Other);
                }
            }
        }
        for (int pair = 0; pair < _preferred.Length; pair++)
        {
            (int one, int other) = _apart[pair];
            int preferred = _preferred[pair];
            if (preferred >= 0)
            {
                (bool isInOne, bool isInOther) = (IsHeld(one), IsHeld(other));
                int chosen = isInOne == isInOther ? isInOne && IsThere(one) != IsThere(other) ? IsThere(one) ? one : other : preferred : isInOne ? one : other;
                GiveWay(chosen == one ? other : one, chosen, preferred);
            }
        }
    }

    private void GiveWay(int area, int chosen, int preferred)
    {
        _inReach.Remove(area);
        _kept.Remove(area);
        if (_loaded.Contains(area))
        {
            _givingWay.Add(area);
        }
        if (IsThere(area) && !IsThere(chosen))
        {
            _inReach.Remove(chosen);
            _waitsFor[chosen] = area;
        }
        else if (preferred == area)
        {
            _waitsFor[area] = chosen;
        }
    }

    // Whoever is away needs no ground.
    private bool IsHeld(int area)
    {
        foreach (Source source in _inOrder)
        {
            if (source.Area == area && source.Rank != SourceRank.Away)
            {
                return true;
            }
        }
        return false;
    }

    // Which of two areas a source would have there, or -1 if it reaches neither.
    private int Prefer(IJoinedAreas areas, Source source, int one, int other)
    {
        (bool isOneThere, bool isOtherThere) = (IsThere(one), IsThere(other));
        bool reachesOne = (isOneThere ? _waysKept : _waysLoaded).TryGetValue(one, out Way toOne);
        bool reachesOther = (isOtherThere ? _waysKept : _waysLoaded).TryGetValue(other, out Way toOther);
        if (!reachesOne || !reachesOther)
        {
            return reachesOne ? one : reachesOther ? other : -1;
        }
        if (isOneThere != isOtherThere)
        {
            (Way there, Way next) = isOneThere ? (toOne, toOther) : (toOther, toOne);
            bool changes = next.Links < there.Links && (next.Links == 0 || HasGoneOn(areas, source, there, next));
            return changes == isOneThere ? other : one;
        }
        return toOne.Links != toOther.Links ? toOne.Links < toOther.Links ? one : other
            : Vector3.DistanceSquared(source.CheckedAt, toOther.Entry) < Vector3.DistanceSquared(source.CheckedAt, toOne.Entry) ? other : one;
    }

    // The numbers of links change where a source goes from one area into the next, and somebody who stands about there would have the two change places again and again.
    private bool HasGoneOn(IJoinedAreas areas, Source source, in Way there, in Way next)
    {
        if (there.First == next.First)
        {
            return true;
        }
        float behind = DistanceToLink(areas, source, there.First);
        return behind >= _changeBeyondMeters || DistanceToLink(areas, source, next.First) < behind;
    }

    private static float DistanceToLink(IJoinedAreas areas, Source source, int neighbour)
    {
        float nearest = float.PositiveInfinity;
        int count = areas.GetLinkCount(source.CheckedArea);
        for (int index = 0; index < count; index++)
        {
            AreaLink link = areas.GetLink(source.CheckedArea, index);
            if (link.Neighbour == neighbour)
            {
                nearest = Math.Min(nearest, Vector3.Distance(source.CheckedAt, link.Point));
            }
        }
        return nearest;
    }

    private void FindWays(IJoinedAreas areas, Source source, ReachShape shape, Dictionary<int, Way> into)
    {
        into.Clear();
        into.Add(source.CheckedArea, new(0, source.CheckedArea, source.CheckedAt));
        _pending.Enqueue(source.CheckedArea);
        while (_pending.TryDequeue(out int area))
        {
            Way way = into[area];
            int count = areas.GetLinkCount(area);
            for (int index = 0; index < count; index++)
            {
                AreaLink link = areas.GetLink(area, index);
                if (shape.Holds(source.CheckedAt, link.Point)
                    && into.TryAdd(link.Neighbour, new(way.Links + 1, way.Links == 0 ? link.Neighbour : way.First, link.Point)))
                {
                    _pending.Enqueue(link.Neighbour);
                }
            }
        }
    }

    /// <summary>Whether a source keeps an area, as the last <see cref="Update"/> worked it out, or stands on no known area. One that another area waits for is kept only by
    /// whoever stands in it.</summary>
    internal bool Keeps(IJoinedAreas areas, int source, int area, out bool isOnKnownArea)
    {
        if (!_sources.TryGetValue(source, out Source? known))
        {
            isOnKnownArea = true;
            return false;
        }
        isOnKnownArea = known.CheckedArea >= 0 && known.CheckedArea < areas.Count;
        if (!isOnKnownArea)
        {
            return false;
        }
        if (_waitsFor.ContainsValue(area))
        {
            return known.CheckedArea == area && known.Rank != SourceRank.Away;
        }
        _reached.Clear();
        Walk(areas, known, _settings.Kept, _reached, known.CheckedArea);
        return _reached.Contains(area);
    }

    // Each source walks on its own, since it may reach links from an area that another source reached without them.
    private void Walk(IJoinedAreas areas, Source source, ReachShape shape, HashSet<int> into) => Walk(areas, source, shape, into, source.Area);

    private void Walk(IJoinedAreas areas, Source source, ReachShape shape, HashSet<int> into, int start)
    {
        _visited.Clear();
        _visited.Add(start);
        _pending.Enqueue(start);
        while (_pending.TryDequeue(out int area))
        {
            into.Add(area);
            int count = areas.GetLinkCount(area);
            for (int index = 0; index < count; index++)
            {
                AreaLink link = areas.GetLink(area, index);
                if (shape.Holds(source.CheckedAt, link.Point) && _visited.Add(link.Neighbour))
                {
                    _pending.Enqueue(link.Neighbour);
                }
            }
        }
    }
}
