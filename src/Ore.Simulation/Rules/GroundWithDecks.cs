// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Asks the ground of a deck, in its own frame, about whoever rides on a platform, and the navigator of the game about everybody else. The region of the place where a question
/// begins tells which one, or else its position, so nobody who asks has to know of rides.</summary>
internal sealed partial class GroundWithDecks(INavigator navigator, RuleRunner runner, RuleSchema schema) : INavigator
{
    // Walkers keep away from the edge of a deck, and its ground ends there. Whoever stood nearer as the ride began finds onto it from this far.
    private const float MostMetersBeside = 1;

    private const float LeastMetersBeside = 0.01f;

    // As far as a navigator lets a corner lie beside its ground.
    private const float NearTheCorner = 0.05f;

    private readonly INavigator _navigator = navigator;
    private readonly RuleRunner _runner = runner;
    private readonly RuleSchema _schema = schema;

    // One for each platform, since what is closed on one deck is open on another of the same shape.
    private readonly Dictionary<EntityId, (ulong Shape, INavigator Ground)> _decks = [];
    private readonly List<NavigationPlace> _places = [];
    private readonly List<NavigationPlace> _goalsOnGround = [];
    private long _nodesOnDecks;

    /// <summary>Takes the deck of a stop at which a platform stands now for that of the platform.</summary>
    public void NoteStop(ulong stop, EntityId platform)
    {
        if (_navigator.FindDeck(stop) is not { } deck)
        {
            return;
        }
        PlatformFrame frame = _runner.Platforms.FrameOf(platform);
        _runner.Store.Set(platform, _schema.DeckOfPlatform, new(deck.Shape, new(frame.ToDeck(deck.Position), deck.YawRadians - frame.Facing)));
        MakeDeck(platform, deck.Shape);
    }

    /// <summary>Makes the ground of the decks that is not there yet, such as after a load or once the region of a stop has come.</summary>
    public void MakeDecks()
    {
        foreach (EntityId platform in _runner.Store.With(_schema.DeckOfPlatform))
        {
            MakeDeck(platform, _runner.Store.Get(platform, _schema.DeckOfPlatform).Shape);
        }
    }

    public void Forget(EntityId platform) => _decks.Remove(platform);

    public bool HasGround(EntityId platform) => TryFindDeck(new(default, KeptPlace.RegionOf(platform)), out Deck deck) && deck.Ground is not null;

    private void MakeDeck(EntityId platform, ulong shape)
    {
        if ((!_decks.TryGetValue(platform, out (ulong Shape, INavigator Ground) made) || made.Shape != shape) && _navigator.MakeDeck(shape) is { } ground)
        {
            _decks[platform] = (shape, ground);
            CloseBoxesOn(platform, ground);
        }
    }

    // The platform on whose deck a place is, or the default for the world. A place can be older than the ride, or be kept until after it.
    private EntityId GroundOf(in NavigationPlace place)
    {
        EntityId platform = place.Region is { } region ? KeptPlace.PlatformOf(region) : _runner.Platforms.FindPlatformAt(place.Position);
        return platform != default && _runner.Platforms.IsOnTheWay(platform) ? platform : default;
    }

    private bool TryFindDeck(in NavigationPlace start, out Deck deck) => TryGetDeck(GroundOf(start), out deck);

    private bool TryGetDeck(EntityId platform, out Deck deck)
    {
        if (platform == default)
        {
            deck = default;
            return false;
        }
        PlatformFrame volume = _runner.Platforms.FrameOf(platform);
        if (!_runner.Store.TryGet(platform, _schema.DeckOfPlatform, out DeckOfPlatform known))
        {
            deck = new(null, volume, KeptPlace.RegionOf(platform));
            return true;
        }
        INavigator? ground = _decks.TryGetValue(platform, out (ulong Shape, INavigator Ground) made) && made.Shape == known.Shape ? made.Ground : null;
        deck = new(ground, new(volume.ToWorld(known.Frame.Position), volume.Facing + known.Frame.Facing), KeptPlace.RegionOf(platform));
        return true;
    }

    // No way leads onto other ground, but one can lead to within a range of somebody there.
    private PathResult FindPathOnGround(EntityId platform, in PathRequest request, List<NavigationPlace> corners)
    {
        _goalsOnGround.Clear();
        foreach (ref readonly NavigationPlace goal in request.Goals)
        {
            if (GroundOf(goal) == platform)
            {
                _goalsOnGround.Add(goal);
            }
        }
        corners.Clear();
        if (_goalsOnGround.Count == 0)
        {
            return new(PathStatus.NoWay, -1, 0, 0);
        }
        PathResult result = FindPathFrom(platform, request with { Goals = CollectionsMarshal.AsSpan(_goalsOnGround) }, corners);
        return result.Goal < 0 ? result : result with { Goal = request.Goals.IndexOf(_goalsOnGround[result.Goal]) };
    }

    private bool IsAnyOnOtherGround(EntityId platform, ReadOnlySpan<NavigationPlace> places)
    {
        foreach (ref readonly NavigationPlace place in places)
        {
            if (GroundOf(place) != platform)
            {
                return true;
            }
        }
        return false;
    }

    // Finds where on its ground somebody begins who stands beside it.
    private static bool TryFindStart(INavigator deck, int agentType, NavigationPlace place, out NavigationPlace start, out bool isBeside)
    {
        isBeside = false;
        start = place;
        bool hasGround = deck.TryLocate(agentType, place, out NavigationPlace below);
        if (hasGround && GroundRunner.LengthAlongGround(below.Position - place.Position) < LeastMetersBeside)
        {
            return true;
        }
        if (deck.TryFindNearestGround(agentType, place, MostMetersBeside, out NavigationPlace nearest))
        {
            (start, isBeside) = (nearest, true);
        }
        return hasGround || isBeside;
    }

    public long Revision => _navigator.Revision + _timesClosed;

    public long Additions => _navigator.Additions + _timesOpened;

    public long CostChanges => _navigator.CostChanges;

    public long VisitedNodes => _navigator.VisitedNodes + _nodesOnDecks;

    public IReadOnlyCollection<string> Pieces => _navigator.Pieces;

    public IReadOnlyCollection<string> Terrains => _navigator.Terrains;

    public void SetTerrainCost(string terrain, float cost) => _navigator.SetTerrainCost(terrain, cost);

    public bool IsLoaded(Vector3 point) => _navigator.IsLoaded(point);

    public int AddAgentType(NavigationAgentType agentType) => _navigator.AddAgentType(agentType);

    public bool TryLocate(int agentType, NavigationPlace place, out NavigationPlace ground)
    {
        if (!TryFindDeck(place, out Deck deck))
        {
            return _navigator.TryLocate(agentType, KeptPlace.OffDecks(place), out ground);
        }
        ground = default;
        return deck.Ground?.TryLocate(agentType, deck.ToDeck(place), out ground) == true && deck.Finds(ref ground);
    }

    // The terrain belongs to a stop, and on the way the deck is plain ground.
    public string? GetTerrain(NavigationPlace place) => TryFindDeck(place, out _) ? null : _navigator.GetTerrain(KeptPlace.OffDecks(place));

    public bool CanStand(int agentType, NavigationPlace place, float radius) =>
        TryFindDeck(place, out Deck deck) ? deck.Ground?.CanStand(agentType, deck.ToDeck(place), radius) == true : _navigator.CanStand(agentType, KeptPlace.OffDecks(place), radius);

    public bool IsOpen(int agentType, NavigationPlace place, float radius) =>
        TryFindDeck(place, out Deck deck) ? deck.Ground?.IsOpen(agentType, deck.ToDeck(place), radius) == true : _navigator.IsOpen(agentType, KeptPlace.OffDecks(place), radius);

    public bool CanReach(int agentType, NavigationPlace start, NavigationPlace goal, float range) =>
        GroundOf(start) is var platform
        && (range > 0 || GroundOf(goal) == platform)
        && (TryGetDeck(platform, out Deck deck)
            ? deck.Ground is { } ground && TryFindStart(ground, agentType, deck.ToDeck(start), out NavigationPlace from, out _) && ground.CanReach(agentType, from, deck.ToDeck(goal), range)
            : _navigator.CanReach(agentType, KeptPlace.OffDecks(start), KeptPlace.OffDecks(goal), range));

    public bool TryFindNearestReachable(int agentType, NavigationPlace start, NavigationPlace wanted, float within, out NavigationPlace found)
    {
        if (!TryFindDeck(start, out Deck deck))
        {
            return _navigator.TryFindNearestReachable(agentType, KeptPlace.OffDecks(start), KeptPlace.OffDecks(wanted), within, out found);
        }
        found = default;
        return deck.Ground is { } ground
            && TryFindStart(ground, agentType, deck.ToDeck(start), out NavigationPlace from, out _)
            && ground.TryFindNearestReachable(agentType, from, deck.ToDeck(wanted), within, out found)
            && deck.Finds(ref found);
    }

    public bool TryFindNearestGround(int agentType, NavigationPlace wanted, float within, out NavigationPlace found)
    {
        if (!TryFindDeck(wanted, out Deck deck))
        {
            return _navigator.TryFindNearestGround(agentType, KeptPlace.OffDecks(wanted), within, out found);
        }
        found = default;
        return deck.Ground?.TryFindNearestGround(agentType, deck.ToDeck(wanted), within, out found) == true && deck.Finds(ref found);
    }

    public bool TryFindGroundBelow(int agentType, NavigationPlace place, float depth, out NavigationPlace ground)
    {
        if (!TryFindDeck(place, out Deck deck))
        {
            return _navigator.TryFindGroundBelow(agentType, KeptPlace.OffDecks(place), depth, out ground);
        }
        ground = default;
        return deck.Ground?.TryFindGroundBelow(agentType, deck.ToDeck(place), depth, out ground) == true && deck.Finds(ref ground);
    }

    // Few walk on a deck, and a search there is short.
    public long FindSharedGoal(int agentType, NavigationPlace goal, float range) => TryFindDeck(goal, out _) ? 0 : _navigator.FindSharedGoal(agentType, KeptPlace.OffDecks(goal), range);

    public ISharedPathSearch? BeginSharedSearch(int agentType, long goal) => _navigator.BeginSharedSearch(agentType, goal);

    public PathResult FindPath(in PathRequest request, List<NavigationPlace> corners)
    {
        EntityId platform = GroundOf(request.Start);
        return request is { Range: 0, AllowNearestReachable: false } && IsAnyOnOtherGround(platform, request.Goals)
            ? FindPathOnGround(platform, request, corners)
            : FindPathFrom(platform, request, corners);
    }

    private PathResult FindPathFrom(EntityId platform, in PathRequest request, List<NavigationPlace> corners)
    {
        if (!TryGetDeck(platform, out Deck deck))
        {
            return _navigator.FindPath(request with { Start = KeptPlace.OffDecks(request.Start), Goals = OffDecks(request.Goals) }, corners);
        }
        corners.Clear();
        NavigationPlace start = deck.ToDeck(request.Start);
        if (deck.Ground is not { } ground || !TryFindStart(ground, request.AgentType, start, out NavigationPlace from, out bool isBeside))
        {
            return new(PathStatus.NoGroundAtStart, -1, 0, 0);
        }
        long before = ground.VisitedNodes;
        PathResult result = ground.FindPath(request with { Start = from, Goals = ToDeck(deck, request.Goals), SharedSearch = null }, corners);
        _nodesOnDecks += ground.VisitedNodes - before;
        if (isBeside && corners.Count > 0)
        {
            corners.Insert(0, start);
        }
        deck.ToWorld(corners);
        return result;
    }

    public bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners) => IsClear(agentType, corners, out _);

    public bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners, out float cost)
    {
        cost = 0;
        EntityId platform = corners.IsEmpty ? default : GroundOf(corners[0]);
        if (!corners.IsEmpty && IsAnyOnOtherGround(platform, corners[1..]))
        {
            return false;
        }
        if (!TryGetDeck(platform, out Deck deck))
        {
            return _navigator.IsClear(agentType, OffDecks(corners), out cost);
        }
        if (deck.Ground is not { } ground)
        {
            return false;
        }
        Span<NavigationPlace> onDeck = ToDeck(deck, corners);
        if (!TryFindStart(ground, agentType, onDeck[0], out NavigationPlace from, out bool isBeside)
            // From beside the ground the only way leads to the nearest of it.
            || (isBeside && onDeck.Length > 1 && GroundRunner.LengthAlongGround(onDeck[1].Position - from.Position) > NearTheCorner))
        {
            return false;
        }
        onDeck[0] = from;
        return ground.IsClear(agentType, onDeck, out cost);
    }

    public void AddHeights(int agentType, List<NavigationPlace> corners)
    {
        if (corners.Count == 0 || !TryFindDeck(corners[0], out Deck deck))
        {
            foreach (ref NavigationPlace corner in CollectionsMarshal.AsSpan(corners))
            {
                corner = KeptPlace.OffDecks(corner);
            }
            _navigator.AddHeights(agentType, corners);
            return;
        }
        for (int index = 0; index < corners.Count; index++)
        {
            corners[index] = deck.ToDeck(corners[index]);
        }
        deck.Ground?.AddHeights(agentType, corners);
        deck.ToWorld(corners);
    }

    public NavigationPlace MoveAlong(int agentType, NavigationPlace start, Vector3 target)
    {
        if (!TryFindDeck(start, out Deck deck))
        {
            return _navigator.MoveAlong(agentType, KeptPlace.OffDecks(start), target);
        }
        NavigationPlace place = deck.ToDeck(start);
        if (deck.Ground is not { } ground || !TryFindStart(ground, agentType, place, out NavigationPlace from, out bool isBeside))
        {
            return start;
        }
        Vector3 to = deck.Frame.ToDeck(target);
        if (!isBeside)
        {
            return deck.ToWorld(ground.MoveAlong(agentType, place, to));
        }
        // Towards where the way leads on the ground from the nearest point of it, and no farther than they would go, so that they walk onto the ground and are not put there. What leads
        // away from the ground is lost.
        Vector3 way = to - place.Position;
        Vector3 back = (from.Position - place.Position) with { Y = 0 };
        float towards = back == Vector3.Zero ? 0 : Vector3.Dot(way, Vector3.Normalize(back));
        NavigationPlace end = ground.TryFindNearestGround(agentType, new(to), MostMetersBeside, out NavigationPlace nearest) ? ground.MoveAlong(agentType, from, nearest.Position) : from;
        float most = Math.Min(GroundRunner.LengthAlongGround(way), GroundRunner.LengthAlongGround(end.Position - from.Position) + Math.Max(0, towards));
        Vector3 toEnd = end.Position - place.Position;
        float left = GroundRunner.LengthAlongGround(toEnd);
        return most == 0 ? start : deck.ToWorld(left <= most ? end : new(place.Position + (toEnd * (most / left))));
    }

    public int FindEdges(int agentType, NavigationPlace place, float radius, Span<GroundEdge> edges)
    {
        if (!TryFindDeck(place, out Deck deck))
        {
            return _navigator.FindEdges(agentType, KeptPlace.OffDecks(place), radius, edges);
        }
        NavigationPlace onDeck = deck.ToDeck(place);
        // A navigator measures from the ground nearest to a place, and that can be farther away.
        if (deck.Ground is not { } ground || !TryFindStart(ground, agentType, onDeck, out NavigationPlace from, out _) || GroundRunner.LengthAlongGround(from.Position - onDeck.Position) > radius)
        {
            return 0;
        }
        int count = ground.FindEdges(agentType, onDeck, radius, edges);
        foreach (ref GroundEdge edge in edges[..count])
        {
            edge = new(deck.Frame.ToWorld(edge.Start), deck.Frame.ToWorld(edge.End));
        }
        return count;
    }

    public void FindLines(Vector3 middle, float radius, List<GroundLine> found) => _navigator.FindLines(middle, radius, found);

    public bool SetObstacle(ulong key, in NavigationObstacle obstacle) => _navigator.SetObstacle(key, obstacle);

    public bool RemoveObstacle(ulong key) => _navigator.RemoveObstacle(key);

    public void SetClosed(ulong key, bool closed) => _navigator.SetClosed(key, closed);

    public DeckGround? FindDeck(ulong key) => _navigator.FindDeck(key);

    public INavigator? MakeDeck(ulong shape) => _navigator.MakeDeck(shape);

    private Span<NavigationPlace> ToDeck(in Deck deck, ReadOnlySpan<NavigationPlace> places)
    {
        _places.Clear();
        foreach (ref readonly NavigationPlace place in places)
        {
            _places.Add(deck.ToDeck(place));
        }
        return CollectionsMarshal.AsSpan(_places);
    }

    private ReadOnlySpan<NavigationPlace> OffDecks(ReadOnlySpan<NavigationPlace> places)
    {
        bool isAnyMarked = false;
        foreach (ref readonly NavigationPlace place in places)
        {
            isAnyMarked |= KeptPlace.OffDecks(place).Region != place.Region;
        }
        if (!isAnyMarked)
        {
            return places;
        }
        _places.Clear();
        foreach (ref readonly NavigationPlace place in places)
        {
            _places.Add(KeptPlace.OffDecks(place));
        }
        return CollectionsMarshal.AsSpan(_places);
    }

    /// <param name="Ground">Null if the platform has none, or while none of the stops with it is loaded, and then nobody finds any.</param>
    /// <param name="Frame">Where it is in the world now.</param>
    /// <param name="Region">What marks the places on it.</param>
    private readonly record struct Deck(INavigator? Ground, PlatformFrame Frame, NavigationRegion? Region)
    {
        public NavigationPlace ToDeck(in NavigationPlace place) => new(Frame.ToDeck(place.Position));

        public NavigationPlace ToWorld(in NavigationPlace place) => new(Frame.ToWorld(place.Position), Region);

        public bool Finds(ref NavigationPlace place)
        {
            place = ToWorld(place);
            return true;
        }

        public void ToWorld(List<NavigationPlace> places)
        {
            foreach (ref NavigationPlace place in CollectionsMarshal.AsSpan(places))
            {
                place = ToWorld(place);
            }
        }
    }
}
