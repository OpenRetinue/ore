// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Content;
using Ore.Physics;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things.Moving;

namespace Ore.Simulation.Regions;

/// <summary>What keeps the world awake, which is people, named places and the uses of <see cref="KeepsAwake"/>, and the region that each of them is in. It knows also that of others whom the game follows.</summary>
/// <param name="world">The world.</param>
/// <param name="map">The pieces and regions.</param>
/// <param name="pieces">The pieces by their place.</param>
/// <param name="regions">Which regions the sources reach, which is told where each of them is.</param>
internal sealed class RegionSources(World world, RegionMap map, ISpatialIndex pieces, AreaInterest regions)
{
    private readonly World _world = world;
    private readonly RegionMap _map = map;
    private readonly ISpatialIndex _pieces = pieces;
    private readonly AreaInterest _regions = regions;
    private readonly RegionFollower _follower = new(world, map, pieces);

    // Each source has a number, given in the order in which they come.
    private readonly Dictionary<EntityId, int> _who = [];
    private readonly Dictionary<string, int> _named = [];

    // The uses of KeepsAwake. They are in a save themselves, so the numbers of their sources are not.
    private readonly Dictionary<EntityId, int> _keepers = [];

    // Of the named places and the uses of KeepsAwake, by the numbers of their sources.
    private readonly Dictionary<int, Vector3> _places = [];
    private readonly Dictionary<int, int> _placeRegions = [];
    private readonly HashSet<EntityId> _keptByThemselves = [];
    private readonly List<Vector3> _onLoadedGround = [];

    // The numbers of the uses of KeepsAwake without a place of their own, with those who have them.
    private readonly Dictionary<int, EntityId> _ownersByKeeper = [];
    private readonly HashSet<EntityId> _followed = [];
    private readonly List<EntityId> _ended = [];
    private readonly List<EntityId> _rooms = [];
    private readonly HashSet<EntityId> _flagged = [];
    private readonly List<EntityId> _kept = [];
    private readonly List<(int Source, string Name)> _keptNames = [];
    private readonly List<SavedPlace> _keptPlaces = [];
    private int _next;

    /// <summary>Where the sources are, as the last <see cref="Update"/> found them.</summary>
    public List<Vector3> Feet { get; } = [];

    public void Add(EntityId who)
    {
        if (_who.TryAdd(who, _next))
        {
            _next++;
            KeepSources();
        }
    }

    public void Remove(EntityId who)
    {
        if (_who.Remove(who, out int source))
        {
            _regions.RemoveSource(source);
            ForgetRegion(who);
            KeepSources();
        }
    }

    public bool Contains(EntityId who) => _who.ContainsKey(who);

    /// <summary>Whether one of them is a source.</summary>
    public bool ContainsAny(List<EntityId> members)
    {
        foreach (EntityId member in members)
        {
            if (_who.ContainsKey(member))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Sets a named place.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="at">Where it is.</param>
    /// <param name="region">The region that it lies in, or null to find it by the place.</param>
    public void Set(string name, Vector3 at, int? region = null)
    {
        int source = PutPlace(name, at);
        if (region is { } number)
        {
            _placeRegions[source] = number;
        }
        KeepPlaces();
    }

    public void Remove(string name)
    {
        if (_named.Remove(name, out int source))
        {
            ForgetPlace(source);
            KeepPlaces();
        }
    }

    /// <summary>A rule <see cref="KeepsAwake"/> is in use now.</summary>
    public void AddKeeper(EntityId keeper)
    {
        if (_keepers.TryAdd(keeper, _next))
        {
            _next++;
        }
    }

    /// <summary>Finds the place that a use of <see cref="KeepsAwake"/> keeps, if it was looked at and lies in a region.</summary>
    public bool TryGetPlaceOf(EntityId keeper, out Vector3 at, out int region)
    {
        (at, region) = (default, -1);
        if (!_keepers.TryGetValue(keeper, out int source) || !_places.TryGetValue(source, out at))
        {
            return false;
        }
        region = _placeRegions.GetValueOrDefault(source, -1);
        return region >= 0;
    }

    /// <summary>Whether somebody has a rule <see cref="KeepsAwake"/> that keeps what is around them.</summary>
    public bool IsKeptByThemselves(EntityId who) => _keptByThemselves.Contains(who);

    /// <summary>Has the region of somebody known who is no source.</summary>
    public void Follow(EntityId who)
    {
        if (_followed.Add(who))
        {
            KeepFollowed();
        }
    }

    public void StopFollowing(EntityId who)
    {
        if (_followed.Remove(who))
        {
            ForgetRegion(who);
            KeepFollowed();
        }
    }

    /// <summary>The region of a source or of somebody who is followed.</summary>
    public bool TryGetRegion(EntityId who, out int region) => _follower.TryGet(who, out region);

    /// <inheritdoc cref="RegionFollower.Expect"/>
    public void Expect(EntityId who, int region) => _follower.Expect(who, region);

    /// <inheritdoc cref="RegionFollower.Arrive"/>
    public void Arrive(EntityId who) => _follower.Arrive(who);

    /// <summary>Whether a place is near a source as they are now, which the last update may not have seen.</summary>
    public bool IsAnyNear(Vector3 at, in ReachShape reach)
    {
        foreach (Vector3 source in _places.Values)
        {
            if (reach.Holds(source, at))
            {
                return true;
            }
        }
        foreach (EntityId source in _who.Keys)
        {
            if (_world.View.Exists(source) && WorldRegions.TryGetFeet(_world.View, source, out Vector3 feet) && reach.Holds(feet, at))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether a source that does not come along stands in a region that is never there together with another one.</summary>
    public bool IsHeldApart(int region, IReadOnlyCollection<EntityId> travellers, out EntityId who, out int held)
    {
        foreach (EntityId source in _who.Keys)
        {
            if (!travellers.Contains(source) && _world.View.Exists(source) && RankOf(_world.View, source) != SourceRank.Away && _follower.TryGet(source, out int own) && _map.AreApart(own, region))
            {
                (who, held) = (source, own);
                return true;
            }
        }
        who = default;
        foreach ((int source, int own) in _placeRegions)
        {
            bool holdsNothing = _ownersByKeeper.TryGetValue(source, out EntityId owner) && (travellers.Contains(owner) || IsAwayForLong(_world.View, owner));
            if (own >= 0 && !holdsNothing && _map.AreApart(own, region))
            {
                held = own;
                return true;
            }
        }
        held = -1;
        return false;
    }

    /// <summary>Finds the sources that keep a region and those that stand on no known region, which keep every region.</summary>
    public void FindKeeping(int number, ICollection<EntityId> who, ICollection<string> places)
    {
        foreach ((EntityId entity, int source) in _who)
        {
            if (_regions.Keeps(_map.Regions, source, number, out bool isKnown) || !isKnown)
            {
                who.Add(entity);
            }
        }
        foreach ((EntityId keeper, int source) in _keepers)
        {
            if (_places.ContainsKey(source) && _world.View.Exists(keeper) && (_regions.Keeps(_map.Regions, source, number, out bool isKnown) || !isKnown))
            {
                who.Add(_world.View.GetOwner(keeper));
            }
        }
        foreach ((string name, int source) in _named)
        {
            if (_regions.Keeps(_map.Regions, source, number, out bool isKnown) || !isKnown)
            {
                places.Add(name);
            }
        }
    }

    /// <summary>Finds where all of them are now, and lets go of those who are gone.</summary>
    public void Update()
    {
        WorldView view = _world.View;
        Feet.Clear();
        foreach ((EntityId who, int source) in _who)
        {
            if (_world.IsGone(who))
            {
                _ended.Add(who);
            }
            else if (view.Exists(who) && WorldRegions.TryGetFeet(view, who, out Vector3 feet))
            {
                Put(source, feet, _follower.Update(who, feet, FindRegionOfDeck(view, who)), RankOf(view, who));
            }
        }
        foreach (EntityId who in _followed)
        {
            if (_world.IsGone(who))
            {
                _ended.Add(who);
            }
            else if (!_who.ContainsKey(who) && view.Exists(who) && WorldRegions.TryGetFeet(view, who, out Vector3 feet))
            {
                _follower.Update(who, feet, FindRegionOfDeck(view, who));
            }
        }
        // Who is gone keeps nothing, as after a load, where the save leaves them out.
        foreach (EntityId ended in _ended)
        {
            Remove(ended);
            StopFollowing(ended);
        }
        _ended.Clear();
        PlaceKeepers(view);
        Feet.AddRange(_onLoadedGround);
        foreach ((int source, Vector3 at) in _places)
        {
            int region = _map.FindRegionAt(at, _placeRegions.GetValueOrDefault(source, -1), _pieces, out _);
            _placeRegions[source] = region;
            Put(source, at, region, _map.NumbersApart.Count == 0 || !_keepers.ContainsValue(source) ? SourceRank.Follows
                : _ownersByKeeper.TryGetValue(source, out EntityId owner) && IsAwayForLong(view, owner) ? SourceRank.Away
                : SourceRank.Keeps);
        }
    }

    /// <summary>Takes up what the save says. The numbers go by this order.</summary>
    public void Restore()
    {
        foreach (EntityId who in _world.Store.With(_map.States.Source))
        {
            _who.Add(who, _next++);
        }
        foreach (EntityId who in _world.Store.With(_map.States.Followed))
        {
            _followed.Add(who);
        }
        _follower.Restore();
        foreach (ListEntry<SavedPlace> place in _world.Store.Entries(_world.Entity, _map.States.Places))
        {
            int source = PutPlace(place.Value.Name, place.Value.At);
            if (place.Value.Region is { } region && _map.FindRegion(region) is >= 0 and int number)
            {
                _placeRegions[source] = number;
            }
        }
        List<EntityId> keepers = [];
        _world.View.FindRules<KeepsAwake>(keepers);
        keepers.ForEach(AddKeeper);
    }

    /// <summary>Writes for a save who is a source and who is followed.</summary>
    public void KeepWho()
    {
        KeepSources();
        KeepFollowed();
    }

    /// <summary>Writes the named places for a save.</summary>
    public void KeepPlaces()
    {
        _keptNames.Clear();
        foreach ((string name, int source) in _named)
        {
            _keptNames.Add((source, name));
        }
        _keptNames.Sort(static (one, other) => one.Source.CompareTo(other.Source));
        _keptPlaces.Clear();
        foreach ((int source, string name) in _keptNames)
        {
            int region = _placeRegions.GetValueOrDefault(source, -1);
            _keptPlaces.Add(new SavedPlace(name, _places[source], region < 0 ? null : _map.GetRegionName(region)));
        }
        WorldRegions.SetList(_world.Store, _world.Entity, _map.States.Places, CollectionsMarshal.AsSpan(_keptPlaces));
    }

    private void ForgetRegion(EntityId who)
    {
        if (!_who.ContainsKey(who) && !_followed.Contains(who))
        {
            _follower.Forget(who);
        }
    }

    private int PutPlace(string name, Vector3 at)
    {
        if (!_named.TryGetValue(name, out int source))
        {
            _named.Add(name, source = _next++);
        }
        _places[source] = at;
        return source;
    }

    // Those that have ended keep nothing. One that is not in use keeps its number.
    private void PlaceKeepers(WorldView view)
    {
        _keptByThemselves.Clear();
        _ownersByKeeper.Clear();
        _onLoadedGround.Clear();
        foreach ((EntityId keeper, int source) in _keepers)
        {
            if (!view.Exists(keeper))
            {
                _keepers.Remove(keeper);
                ForgetPlace(source);
                continue;
            }
            EntityId owner = view.GetOwner(keeper);
            KeepsAwake parameters = (KeepsAwake)view.GetParameters(keeper);
            Vector3? place = parameters.At;
            Vector3 at = place ?? default;
            if (view.IsIdle(keeper) || (place is null && !WorldRegions.TryGetFeet(view, owner, out at)))
            {
                ForgetPlace(source);
                continue;
            }
            if (parameters.IsOnLoadedGroundOnly)
            {
                _onLoadedGround.Add(at);
                continue;
            }
            _places[source] = at;
            if (place is null)
            {
                _keptByThemselves.Add(owner);
                _ownersByKeeper.Add(source, owner);
            }
        }
    }

    private void ForgetPlace(int source)
    {
        if (_places.Remove(source))
        {
            _placeRegions.Remove(source);
            _regions.RemoveSource(source);
        }
    }

    // On the way it is that of the stop to which the platform goes.
    private int FindRegionOfDeck(WorldView view, EntityId who)
    {
        if (!_map.HasNamedStops)
        {
            return -1;
        }
        view.FindVolumesOf(who, _rooms);
        foreach (EntityId volume in _rooms)
        {
            if (view.TryGetName(volume, out DefinitionId name)
                && _map.FindRegionOfStop(name, view.FindParameters<Ride>(volume)?.To ?? view.GetVolume(volume).Position) is >= 0 and int region)
            {
                return region;
            }
        }
        return -1;
    }

    private void Put(int source, Vector3 at, int region, SourceRank rank = SourceRank.Follows)
    {
        _regions.SetSource(source, at, region, rank);
        Feet.Add(at);
    }

    private static bool IsAwayForLong(WorldView view, EntityId who) => view.IsAway(who) && !view.KeepsBonds(who);

    private SourceRank RankOf(WorldView view, EntityId who) =>
        _map.NumbersApart.Count == 0 ? SourceRank.Follows
        : IsAwayForLong(view, who) ? SourceRank.Away
        : view.TryGetGroup(who, out EntityId group) && view.GetLeader(group) == who ? SourceRank.Leads
        : SourceRank.Follows;

    private void KeepSources()
    {
        _flagged.Clear();
        foreach (EntityId who in _who.Keys)
        {
            _flagged.Add(who);
        }
        KeepFlag(_map.States.Source);
    }

    private void KeepFollowed()
    {
        _flagged.Clear();
        foreach (EntityId who in _followed)
        {
            _flagged.Add(who);
        }
        KeepFlag(_map.States.Followed);
    }

    private void KeepFlag(FlagKind flag)
    {
        EntityStore store = _world.Store;
        _kept.Clear();
        foreach (EntityId who in store.With(flag))
        {
            _kept.Add(who);
        }
        foreach (EntityId who in _kept)
        {
            if (!_flagged.Contains(who) || !_world.View.Exists(who))
            {
                store.Clear(who, flag);
            }
        }
        foreach (EntityId who in _flagged)
        {
            if (_world.View.Exists(who) && !store.Has(who, flag))
            {
                store.Set(who, flag);
            }
        }
    }
}
