// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Parties;
using Ore.Simulation.Rules;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Things.Moving;

namespace Ore.Simulation.Regions;

/// <summary>
/// Keeps a world of regions in step with its sources, such as the members of a party. Regions say what the host is to load and let go;
/// what the levels place in a region is made when it comes. What stands on loaded ground near a source, by straight distance, is awake.
/// Of many who are to wake, a few do in each step: those in a fight with somebody awake first, and then the nearest. Making and removing is spread over steps
/// too, and nothing of a region wakes before all of it is there.
/// What is beyond every source falls asleep, unless it fights somebody awake, and what sleeps is removed after the delay of its kind.
/// </summary>
/// <remarks>Call <see cref="Update"/> between steps, after <see cref="WorldEvents.Deliver"/> and after the game has asked to send somebody away or to bring them
/// back: whom it asks for afterwards may be removed in the same step. Times are world time, which goes on while
/// things sleep. What the levels place is made again when somebody comes near where it was placed or its region comes again, unless it
/// is there or gone for good: its body went after it had died, or it was used up, taken or removed by anybody but the regions. See
/// <see cref="PlacedThing.Respawns"/>. What of it lasts is then as it was, such as an open door, a chest that was emptied and the dead who still
/// lay there.</remarks>
public sealed class WorldRegions : IDisposable
{
    // How many of those that the game adds are checked in a step, which takes less than 1 ms.
    private const int MostAddedInAStep = 250;

    private readonly RegionMap _map;
    private readonly RegionOptions _options;
    private readonly AreaInterest _regions;
    private readonly Departures _departures = new();
    private readonly Dictionary<EntityId, int> _sources = [];
    private readonly Dictionary<string, int> _placeSources = [];
    private readonly Dictionary<int, Vector3> _places = [];

    // The uses of KeepsAwake. They are in a save themselves, so the numbers of their sources are not.
    private readonly Dictionary<EntityId, int> _keepers = [];
    private readonly HashSet<EntityId> _keptByThemselves = [];
    private readonly Sleepers _sleepers;
    private readonly List<Vector3> _feet = [];
    private readonly HashSet<int> _loadedRegions = [];
    private readonly Dictionary<EntityId, Dictionary<EntityId, double>> _fights = [];

    // They live for seconds, so what one had is kept for the next.
    private readonly Stack<Dictionary<EntityId, double>> _freeFights = [];
    private readonly List<EntityId> _found = [];
    private readonly List<EntityId> _insiders = [];
    private readonly List<EntityId> _carriers = [];
    private readonly Stack<EntityId> _newlyNeeded = [];

    // Who was asked about in this update because of a volume that somebody carries: whether they stay awake, or null for those who sleep whoever needs them.
    private readonly Dictionary<EntityId, bool?> _needed = [];
    private readonly List<EntityId> _carried = [];
    private readonly List<EntityId> _endedSources = [];
    private readonly List<EntityId> _waking = [];
    private readonly HashSet<EntityId> _wakingOnce = [];
    private readonly HashSet<EntityId> _judged = [];

    // Whom the last update has asked to return, and where they are. They are awake once that has landed.
    private readonly List<(EntityId Who, Vector3 At)> _askedToWake = [];
    private readonly List<LeftThingDropped> _droppedLeft = [];
    private readonly List<PlacedThing> _toDraw = [];
    private readonly List<(EntityId Who, bool IsSpawner, bool Fights, float Distance)> _wakingInOrder = [];
    private readonly List<EntityId> _stillWaiting = [];
    private readonly List<Departure> _postponed = [];

    // What the regions have asked to remove, until it is gone.
    private readonly HashSet<EntityId> _removing = [];

    // What they are removing or have removed in the last step. It is made again, and so is what goes with it. Of what something else removed before them it is not.
    private readonly HashSet<EntityId> _leaving = [];

    // What they have asked to make asleep, until it is there.
    private readonly HashSet<EntityId> _madeAsleep = [];
    private readonly List<EntityId> _rooms = [];
    private readonly Predicate<EntityId> _isGone;
    private readonly List<EntityId> _endedFights = [];
    private readonly List<EntityId> _kept = [];
    private readonly HashSet<EntityId> _flagged = [];
    private readonly List<SavedFight> _keptFights = [];
    private readonly List<(int Number, int Waiting, double? Since)> _keptRegionNumbers = [];
    private readonly List<SavedRegion> _keptRegions = [];
    private readonly List<(int Source, string Name)> _keptPlaceSources = [];
    private readonly List<SavedPlace> _keptPlaces = [];
    private readonly List<IDisposable> _listeners = [];
    private readonly World _world;
    private readonly Dictionary<int, double?> _toBring = [];
    private readonly ISpatialIndex _pieces;
    private readonly PlacedThings _placed;
    private readonly RegionFollower _follower;
    private readonly HashSet<EntityId> _followed = [];
    private readonly Dictionary<int, int> _placeRegions = [];
    private readonly List<string> _asked = [];
    private readonly HashSet<string> _answered = [];
    // What the game has answered and is not all added yet, and how many of it are. The region may be gone by now.
    private (int Region, PlacedThing[] Things, bool IsAgain)? _adding;
    private int _added;
    private bool _isDisposed;
    private bool _isKept;
    private readonly long _tickAtStart;

    private int _nextSource;

    // For the rules of the world, which know no regions.
    private sealed class Present
    {
        public WorldRegions? Regions { get; set; }
    }

    /// <param name="world">The world, new or loaded. What a save holds of its regions is taken up at once.</param>
    /// <param name="map">The pieces and regions.</param>
    /// <param name="levels">What the levels place.</param>
    /// <param name="options">How far sources reach and how long things wait.</param>
    /// <exception cref="ArgumentException">The settings of a reach are not valid.</exception>
    public WorldRegions(World world, RegionMap map, Levels levels, RegionOptions options)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(options);
        if (!options.Awake.IsValid || !options.KeptAwake.IsValid || !options.Awake.IsWithin(options.KeptAwake))
        {
            throw new ArgumentException($"{options.Awake} needs to lie within {options.KeptAwake}, neither of them negative.", nameof(options));
        }
        MostWokenInAStep = options.MostWokenInAStep;
        MostMadeInAStep = options.MostMadeInAStep;
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MostRemovedInAStep, 1, nameof(options));
        (_map, _options) = (map, options);
        _pieces = world.SpatialIndexes?.CreateIndex() ?? new ScanSpatialIndex();
        map.AddPieces(_pieces);
        _sleepers = new Sleepers(world, map.States.Asleep, options.Awake.Radius);
        _placed = new PlacedThings(
            map, levels, _pieces, _sleepers.CellOf, options.Making is null ? null : Make,
            (view, who) => Ask(options.Lasts, "Whether somebody lasts", who, view.TryGetName(who, out _)) && !Spawners.IsOfSpawner(view, who) && !Abilities.Abilities.IsMade(view, who)
                && !view.IsTransient(who),
            world.ReportFailure);
        _follower = new RegionFollower(world, map, _pieces);
        if (!(options.ChangeBeyondMeters >= 0 && float.IsFinite(options.ChangeBeyondMeters)))
        {
            throw new ArgumentException($"{nameof(options.ChangeBeyondMeters)} needs to be at least 0.", nameof(options));
        }
        _regions = new AreaInterest(options.Regions, map.NumbersApart, options.ChangeBeyondMeters);
        _world = world;
        _isGone = world.IsGone;
        Restore(world);
        _tickAtStart = world.Tick;
        Listen(world);
        world.View.PerWorld<Present>().Regions = this;
        _isKept = true;
    }

    /// <summary>The regions that should be loaded. Tell those that came with <see cref="MarkLoaded"/>.</summary>
    public IEnumerable<string> WantedRegions => _regions.InReach.Select(_map.GetRegionName);

    /// <summary>Puts the regions of <see cref="WantedRegions"/> into a collection, in place of what it held, without making anything, for a
    /// host that asks each step.</summary>
    public void FillWantedRegions(ICollection<string> regions)
    {
        ArgumentNullException.ThrowIfNull(regions);
        regions.Clear();
        foreach (int number in _regions.InReachSet)
        {
            regions.Add(_map.GetRegionName(number));
        }
    }

    /// <summary>The regions that were loaded when the world was saved and that have not been told loaded since, for the host to bring
    /// again. Each counts as loaded only once <see cref="MarkLoaded"/> tells it, and waits to be let go as long as it would have.</summary>
    public IEnumerable<string> RegionsToBring => _toBring.Keys.Order().Select(_map.GetRegionName);

    /// <summary>The names that the levels place and that are not to be made again: those whose body went after they had died, and what was used up,
    /// taken or removed by anybody but the regions.</summary>
    public IReadOnlySet<DefinitionId> Gone => _placed.Gone;

    /// <summary>Somebody whose surroundings are to be there, such as a member of a party.</summary>
    public void AddSource(EntityId who)
    {
        if (_sources.TryAdd(who, _nextSource))
        {
            _nextSource++;
            KeepSources();
        }
    }

    /// <summary>A place whose surroundings are to be there, such as where a scene plays.</summary>
    public void SetSource(string name, Vector3 at)
    {
        ArgumentNullException.ThrowIfNull(name);
        PutSource(name, at);
        KeepPlaces();
    }

    /// <inheritdoc cref="SetSource(string, Vector3)"/>
    /// <param name="name">Any name, by which it is moved and removed.</param>
    /// <param name="at">Where it is.</param>
    /// <param name="region">The region that it lies in, also where the pieces of others hold it.</param>
    internal void SetSource(string name, Vector3 at, string region)
    {
        _placeRegions[PutSource(name, at)] = RegionNumber(region);
        KeepPlaces();
    }

    private int PutSource(string name, Vector3 at)
    {
        if (!_placeSources.TryGetValue(name, out int source))
        {
            _placeSources.Add(name, source = _nextSource++);
        }
        _places[source] = at;
        return source;
    }

    /// <summary>Somebody is no longer a source, so what only they kept is let go after its delay. Nothing happens if they were none.</summary>
    public void RemoveSource(EntityId who)
    {
        if (_sources.Remove(who, out int source))
        {
            Forget(source);
            ForgetRegion(who);
            KeepSources();
        }
    }

    /// <summary>Whether all is there and awake around a rule <see cref="KeepsAwake"/>, as <see cref="IsReadyAt"/> says it of a place. Not before the regions have looked at it,
    /// which they do after the step in which it was attached. In a world without regions all is there.</summary>
    /// <param name="world">The world.</param>
    /// <param name="keeper">The use of the rule.</param>
    public static bool IsReadyAround(WorldView world, EntityId keeper)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.PerWorld<Present>().Regions is not { } regions
            || (regions._keepers.TryGetValue(keeper, out int source) && regions._places.TryGetValue(source, out Vector3 at)
                && regions._placeRegions.GetValueOrDefault(source, -1) is >= 0 and int region && regions.IsReadyAt(at, regions._map.GetRegionName(region)));
    }

    /// <summary>Whether a world has regions, so that a rule <see cref="KeepsAwake"/> does something in it.</summary>
    public static bool AreIn(WorldView world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.PerWorld<Present>().Regions is not null;
    }

    /// <summary>Whether somebody is one of those around whom the regions of a world are there, as the party of a player is. False in a world without regions.</summary>
    [NoAllocation]
    public static bool IsSource(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.PerWorld<Present>().Regions?._sources.ContainsKey(who) == true;
    }

    /// <summary>Whether a place lies in a region that is never there together with the one in which somebody stands who is a source, so that nothing can be made there meanwhile.</summary>
    /// <param name="world">The world.</param>
    /// <param name="at">The place.</param>
    /// <param name="who">Who stands in the way, or the default for a place that something keeps.</param>
    public static bool IsHeldApart(WorldView world, Vector3 at, out EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        who = default;
        return world.PerWorld<Present>().Regions is { HasRegionsApart: true } regions && regions._map.FindPieceAt(at) is >= 0 and int piece
            && regions.IsHeldApart(regions._map.GetRegionName(regions._map.RegionOf(piece)), [], out who, out _);
    }

    /// <summary>Whether a place lies in a region that is not loaded, so that nobody knows its ground yet.</summary>
    public static bool IsToBeLoaded(WorldView world, Vector3 at)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.PerWorld<Present>().Regions is { } regions && regions._map.FindPieceAt(at) is >= 0 and int piece && !regions._loadedRegions.Contains(regions._map.RegionOf(piece));
    }

    internal static void NoteKeepsAwake(WorldView world, EntityId keeper) => world.PerWorld<Present>().Regions?.AddKeeper(keeper);

    private void AddKeeper(EntityId keeper)
    {
        if (_keepers.TryAdd(keeper, _nextSource))
        {
            _nextSource++;
        }
    }

    // Those that have ended keep nothing. One that is not in use keeps its number.
    private void PlaceKeepers(WorldView view)
    {
        _keptByThemselves.Clear();
        foreach ((EntityId keeper, int source) in _keepers)
        {
            if (!view.Exists(keeper))
            {
                _keepers.Remove(keeper);
                ForgetPlace(source);
                continue;
            }
            EntityId owner = view.GetOwner(keeper);
            Vector3? place = ((KeepsAwake)view.GetParameters(keeper)).At;
            Vector3 at = place ?? default;
            if (view.IsIdle(keeper) || (place is null && !TryGetFeet(view, owner, out at)))
            {
                ForgetPlace(source);
                continue;
            }
            _places[source] = at;
            if (place is null)
            {
                _keptByThemselves.Add(owner);
            }
        }
    }

    private void ForgetPlace(int source)
    {
        if (_places.Remove(source))
        {
            _placeRegions.Remove(source);
            Forget(source);
        }
    }

    /// <summary>Has the region of somebody known who is no source, such as a companion elsewhere. Sources are followed by themselves.</summary>
    public void Follow(EntityId who)
    {
        if (_followed.Add(who))
        {
            KeepFollowed();
        }
    }

    /// <summary>Ends <see cref="Follow"/>. The region of a source is known all the same.</summary>
    public void StopFollowing(EntityId who)
    {
        if (_followed.Remove(who))
        {
            ForgetRegion(who);
            KeepFollowed();
        }
    }

    /// <summary>
    /// The region that a source or somebody else whom these regions follow is in, as the last <see cref="Update"/> found it. A change is told as
    /// <see cref="RegionEntered"/>. Whoever is in no piece, such as in the air, stays in the region they were in. Where pieces of several regions hold the place,
    /// it is the region they were in, then one joined to it, then the one with the higher floor. On a platform whose stop names its piece, it is that of the piece.
    /// </summary>
    /// <returns>False for somebody who is not followed, or has been in no piece yet.</returns>
    public bool TryGetRegion(EntityId who, out string region)
    {
        bool isKnown = _follower.TryGet(who, out int number);
        region = isKnown ? _map.GetRegionName(number) : "";
        return isKnown;
    }

    internal bool HasRegion(string region) => _map.FindRegion(region) >= 0;

    /// <summary>Finds where a body can stand in a region that is loaded, nearest to a point, or null if it can nowhere. Others do not count.</summary>
    internal Vector3? FindGround(EntityId who, Vector3 at, string region)
    {
        WorldView view = _world.View;
        if (view.TryFindGround(who, new(at), within: 0, out _))
        {
            return at;
        }
        int number = RegionNumber(region);
        Piece[] pieces = [.. Enumerable.Range(0, _map.Pieces.Count).Where(piece => _map.RegionOf(piece) == number).Select(_map.GetPiece)];
        float most = pieces.Max(piece => Vector3.Distance(at, piece.Min) + Vector3.Distance(piece.Min, piece.Max));
        for (float within = 1; ; within *= 2)
        {
            Vector3? nearest = null;
            foreach (Piece piece in pieces)
            {
                Vector3 inside = Vector3.Clamp(at, piece.Min, piece.Max);
                // Ground above a point does not count, so it is looked for from the top too.
                foreach (Vector3 from in (ReadOnlySpan<Vector3>)[inside, inside with { Y = piece.Max.Y }, ((piece.Min + piece.Max) / 2) with { Y = piece.Max.Y }])
                {
                    if (Vector3.Distance(at, from) <= within && view.TryFindGround(who, new(from), within, out NavigationPlace ground)
                        && _map.FindRegionAt(ground.Position, number, _pieces, out bool isInOne) == number && isInOne
                        && !(nearest is { } other && Vector3.Distance(at, other) <= Vector3.Distance(at, ground.Position)))
                    {
                        nearest = ground.Position;
                    }
                }
            }
            if (nearest is not null || within > most)
            {
                return nearest;
            }
        }
    }

    internal void ExpectIn(EntityId who, string region) => _follower.Expect(who, RegionNumber(region));

    internal void ArriveIn(EntityId who) => _follower.Arrive(who);

    private void ForgetRegion(EntityId who)
    {
        if (!_sources.ContainsKey(who) && !_followed.Contains(who))
        {
            _follower.Forget(who);
        }
    }

    /// <summary>Takes back a place that was given with <see cref="SetSource(string, Vector3)"/>. Nothing happens if there is none of this name.</summary>
    public void RemoveSource(string name)
    {
        if (_placeSources.Remove(name, out int source))
        {
            ForgetPlace(source);
            KeepPlaces();
        }
    }

    /// <summary>Tells that the ground of a region is there now.</summary>
    public void MarkLoaded(string region)
    {
        int number = RegionNumber(region);
        _loadedRegions.Add(number);
        double now = Now(_world);
        if (_toBring.Remove(number, out double? since))
        {
            _regions.MarkLoaded(number, now, since);
        }
        else
        {
            _regions.MarkLoaded(number, now);
            _placed.BeginToMake(_world.View, number);
        }
        if (_options.AddedThings is not null && !_answered.Contains(_map.GetRegionName(number)) && !_placed.ToAsk.Contains(number))
        {
            _placed.AskFor(number);
        }
        KeepLoaded();
    }

    // Once for each region.
    [IgnoreAllocation]
    private bool TryAskForAdded(int number)
    {
        string region = _map.GetRegionName(number);
        PlacedThing[] things;
        try
        {
            things = [.. _options.AddedThings!(_world.View, region)];
        }
        catch (Exception error)
        {
            _world.ReportFailure($"What the game adds to the region '{region}'", default, error);
            return false;
        }
        bool isAgain = _asked.Contains(region);
        if (!isAgain)
        {
            // Before any of them is added, since a save can come before the last one is.
            _asked.Add(region);
            SetList(_world.Store, _world.Entity, _map.States.Asked, [.. _asked.Select(static name => new SavedAsked(name))]);
        }
        _adding = (number, things, isAgain);
        _added = 0;
        return true;
    }

    // Adds so many of what the game has answered, and returns how many that were.
    [IgnoreAllocation]
    private int AddSome(int most)
    {
        (int number, PlacedThing[] things, bool isAgain) = _adding!.Value;
        int first = _added;
        for (; _added < things.Length && _added - first < most; _added++)
        {
            PlacedThing thing = things[_added];
            if (_placed.FindFaultOfAdded(_world.View, thing, number, isAgain) is { } fault)
            {
                _world.ReportFailure($"'{thing.Id}', which the game adds to the region '{_map.GetRegionName(number)}',", default, new ArgumentException(fault));
                continue;
            }
            _placed.Add(_world.View, thing, number);
        }
        int count = _added - first;
        if (_added == things.Length)
        {
            _answered.Add(_map.GetRegionName(number));
            _placed.ToAsk.Remove(number);
            _adding = null;
        }
        return count;
    }

    /// <summary>How much is made in a step at most. It begins as <see cref="RegionOptions.MostMadeInAStep"/>, and is not saved. Behind a loading screen, where nobody
    /// sees a hitch, a game can let everything come at once with <see cref="int.MaxValue"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is less than 1.</exception>
    public int MostMadeInAStep
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            field = value;
        }
    }

    /// <summary>How many wake in a step at most. It begins as <see cref="RegionOptions.MostWokenInAStep"/>, and is as <see cref="MostMadeInAStep"/> for a loading screen.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is less than 1.</exception>
    public int MostWokenInAStep
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            field = value;
        }
    }

    /// <summary>Whether the ground of a region is there and all that it brings has been made. Of what was removed by itself since, while the region stayed, it says
    /// nothing: see <see cref="IsReadyAt"/>.</summary>
    public bool IsReady(string region)
    {
        int number = RegionNumber(region);
        return _loadedRegions.Contains(number) && !_placed.IsBeingMade(number);
    }

    /// <summary>Whether a region is ready and all is there and awake that wakes near a place in it, also of other regions that are loaded and of what was removed since they
    /// came. A loading screen of the game waits for this. The place has to be a source, as <see cref="SetSource(string, Vector3)"/> makes it, or what is missing
    /// there is not made and nobody wakes there. Whom the game or a rule keeps away does not count.</summary>
    /// <param name="at">The place, such as where somebody arrives.</param>
    /// <param name="region">The region that it lies in.</param>
    public bool IsReadyAt(Vector3 at, string region) => IsReady(region) && _placed.IsAllThere(_world, at, _options.Awake, _loadedRegions) && !IsAnybodyToWake(at);

    private bool IsAnybodyToWake(Vector3 place)
    {
        foreach ((EntityId who, Vector3 at) in _askedToWake)
        {
            if (_options.Awake.Holds(place, at) && _world.IsAskedToLeaveOrReturn(who))
            {
                return true;
            }
        }
        foreach (List<(EntityId Who, Vector3 At)> there in _sleepers.Cells)
        {
            foreach ((EntityId who, Vector3 at) in there)
            {
                if (_options.Awake.Holds(place, at) && IsNearSource(at) && IsToWakeNearSource(_world, who))
                {
                    return true;
                }
            }
        }
        return false;
    }

    // As the sources are now, which the last update may not have seen.
    private bool IsNearSource(Vector3 at)
    {
        foreach (Vector3 source in _places.Values)
        {
            if (_options.Awake.Holds(source, at))
            {
                return true;
            }
        }
        foreach (EntityId source in _sources.Keys)
        {
            if (_world.View.Exists(source) && TryGetFeet(_world.View, source, out Vector3 feet) && _options.Awake.Holds(feet, at))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether something that a level places is not in a world now and is made when somebody comes near. Until then nobody can say who is inside a volume or
    /// what has become of a thing.</summary>
    /// <param name="world">The world. In one without regions nothing is made later.</param>
    /// <param name="name">The name of the thing.</param>
    public static bool WillBeMade(WorldView world, DefinitionId name)
    {
        ArgumentNullException.ThrowIfNull(world);
        return !world.TryFind(name, out _) && world.PerWorld<Present>().Regions?._placed.WillBeMade(world, name) == true;
    }

    /// <summary>Whether somebody whose place is in a volume is not in the world now and is made when somebody comes near. They are still there, so the volume is not empty for
    /// good while nobody is in it. That can be asked of a volume that stays while those in it are removed, such as a spawner.</summary>
    /// <param name="world">The world. In one without regions nobody is made later.</param>
    /// <param name="volume">The volume.</param>
    public static bool AreAnyToReturn(WorldView world, EntityId volume)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.PerWorld<Present>().Regions?._placed.AreAnyToReturn(world, world.GetVolume(volume)) == true;
    }

    /// <summary>Who is on a journey that ends inside a volume, such as the party after a load. They are not there yet, and the volume is not empty for good either.</summary>
    /// <param name="world">The world. In one without regions nobody travels.</param>
    /// <param name="volume">The volume.</param>
    public static IReadOnlyList<EntityId> FindArriving(WorldView world, EntityId volume)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.PerWorld<Present>().Regions?.Journeys?.FindArriving(world.GetVolume(volume)) ?? [];
    }

    /// <summary>Finds a thing of a level that something names while the world runs. If the regions have not made it, or have removed it, it is made now, wherever it stands
    /// and also without its ground. It is asleep and is removed again after its delay, with what has changed. What the rule asks of it next comes after that.</summary>
    /// <returns>Whether there is one now. What is gone for good is not made.</returns>
    internal static bool TryFindOrMake(RuleContext rule, DefinitionId name, out EntityId thing)
    {
        if (rule.World.TryFind(name, out thing))
        {
            return true;
        }
        if (rule.World.PerWorld<Present>().Regions is not { } regions || !regions._placed.TryMakeNow(rule, name, regions._madeAsleep, out thing))
        {
            return false;
        }
        if (regions._placed.HasAskedLeft)
        {
            rule.Request(regions._map.States.KeepTakenDown, new KeepTakenDown(rule.World.Entity));
        }
        return true;
    }

    /// <summary>Finds what <see cref="TryFindOrMake"/> has asked for in this step, which nobody finds by its name yet.</summary>
    internal static bool TryFindAsked(WorldView world, DefinitionId name, out EntityId thing)
    {
        thing = default;
        return world.PerWorld<Present>().Regions?._placed.TryFindAsked(world, name, out thing) == true;
    }

    /// <summary>Finds what is kept of a thing of a level that is not in the world and is made when somebody comes near, for a condition that asks about it from afar.</summary>
    /// <param name="world">The world.</param>
    /// <param name="name">The id under which the level places it.</param>
    /// <param name="kept">Its states and rules that last and are not as new, or null if all are as content gives them.</param>
    /// <returns>Whether it is one that is made later, as <see cref="WillBeMade"/> says.</returns>
    public static bool TryFindKept(WorldView world, DefinitionId name, out EntityRecord? kept)
    {
        ArgumentNullException.ThrowIfNull(world);
        kept = null;
        if (!WillBeMade(world, name))
        {
            return false;
        }
        kept = world.PerWorld<Present>().Regions!._placed.FindKept(name);
        return true;
    }

    /// <summary>Finds where something is made that is not in the world and is made when somebody comes near, unless it is dead.</summary>
    internal static bool TryFindPlaceKept(WorldView world, DefinitionId name, out NamedPlace place)
    {
        place = default;
        return world.PerWorld<Present>().Regions?._placed.TryFindPlaceKept(world, name, out place) == true;
    }

    /// <summary>Tells why a region is or is not let go.</summary>
    public RegionStatus GetStatus(string region)
    {
        int number = RegionNumber(region);
        bool isLoaded = _loadedRegions.Contains(number);
        double? beyond = _regions.TryGetBeyondSince(number, out double since) ? Now(_world) - since : null;
        string? waitsFor = _regions.TryGetWaitsFor(number, out int other) ? _map.GetRegionName(other) : null;
        return new RegionStatus(isLoaded, _regions.InReach.Contains(number), _regions.Kept.Contains(number), beyond, _regions.IsKnown, waitsFor);
    }

    /// <summary>Finds the sources that keep a region and those that stand on no known region, which keep every region, as the last
    /// <see cref="Update"/> worked it out. A region that another one waits for is kept only by those who stand in it, see <see cref="RegionStatus.WaitsFor"/>.</summary>
    /// <param name="region">The region.</param>
    /// <param name="who">Gets the entities among them, and those with a rule <see cref="KeepsAwake"/>.</param>
    /// <param name="places">Gets the names of the places among them.</param>
    public void FindSourcesKeeping(string region, ICollection<EntityId> who, ICollection<string> places)
    {
        ArgumentNullException.ThrowIfNull(who);
        ArgumentNullException.ThrowIfNull(places);
        int number = RegionNumber(region);
        foreach ((EntityId entity, int source) in _sources)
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
        foreach ((string name, int source) in _placeSources)
        {
            if (_regions.Keeps(_map.Regions, source, number, out bool isKnown) || !isKnown)
            {
                places.Add(name);
            }
        }
    }

    /// <summary>Whether the ground of a region is there, as <see cref="MarkLoaded"/> told.</summary>
    public bool IsLoaded(string region) => _loadedRegions.Contains(RegionNumber(region));

    /// <summary>Finds a loaded region that has been beyond reach long enough and that nothing needs, and counts it as let go.</summary>
    /// <param name="isNeeded">Whether something in the region still needs it, such as a scene that plays there.</param>
    /// <param name="region">The region to let go.</param>
    public bool TryLetGo(Predicate<string> isNeeded, out string region)
    {
        ArgumentNullException.ThrowIfNull(isNeeded);
        return TryLetGo(isNeeded, static (region, isNeeded) => isNeeded(region), out region);
    }

    /// <inheritdoc cref="TryLetGo(Predicate{string}, out string)"/>
    /// <param name="state">What <paramref name="isNeeded"/> is given, so that it needs to capture nothing.</param>
    /// <param name="isNeeded">Whether something in the region still needs it, such as a scene that plays there.</param>
    /// <param name="region">The region to let go.</param>
    public bool TryLetGo<TState>(TState state, Func<string, TState, bool> isNeeded, out string region)
    {
        ArgumentNullException.ThrowIfNull(isNeeded);
        if (_regions.TryLetGo(Now(_world), (Map: _map, State: state, IsNeeded: isNeeded),
            static (number, asked) => asked.IsNeeded(asked.Map.GetRegionName(number), asked.State), out int number))
        {
            _loadedRegions.Remove(number);
            _placed.StopMaking(number);
            region = _map.GetRegionName(number);
            KeepLoaded();
            return true;
        }
        region = "";
        return false;
    }

    /// <summary>Wakes, puts to sleep, makes and removes what the sources now ask for.</summary>
    /// <exception cref="InvalidOperationException"><see cref="World"/> is in the middle of a step.</exception>
    public void Update()
    {
        World world = _world;
        WorldView view = world.View;
        double now = Now(world);
        _feet.Clear();
        foreach ((EntityId who, int source) in _sources)
        {
            if (world.IsGone(who))
            {
                _endedSources.Add(who);
            }
            else if (view.Exists(who) && TryGetFeet(view, who, out Vector3 feet))
            {
                SetSource(source, feet, _follower.Update(who, feet, FindRegionOfDeck(view, who)), RankOf(view, who));
            }
        }
        foreach (EntityId who in _followed)
        {
            if (world.IsGone(who))
            {
                _endedSources.Add(who);
            }
            else if (!_sources.ContainsKey(who) && view.Exists(who) && TryGetFeet(view, who, out Vector3 feet))
            {
                _follower.Update(who, feet, FindRegionOfDeck(view, who));
            }
        }
        // Who is gone keeps nothing, as after a load, where the save leaves them out.
        foreach (EntityId ended in _endedSources)
        {
            RemoveSource(ended);
            StopFollowing(ended);
        }
        _endedSources.Clear();
        PlaceKeepers(view);
        foreach ((int source, Vector3 at) in _places)
        {
            int region = _map.FindRegionAt(at, _placeRegions.GetValueOrDefault(source, -1), _pieces, out _);
            _placeRegions[source] = region;
            SetSource(source, at, region, _map.NumbersApart.Count > 0 && _keepers.ContainsValue(source) ? SourceRank.Keeps : SourceRank.Follows);
        }
        _regions.Update(_map.Regions, now);
        DropOldFights(now);
        LetNewBodiesGo(view, now);
        _removing.RemoveWhere(_isGone);
        _leaving.RemoveWhere(_isGone);
        _madeAsleep.Clear();
        _placed.ForgetMissing();
        // Only after a step, so that the game can read what it has set in a new world before.
        for (int left = Math.Max(MostAddedInAStep, MostMadeInAStep); left > 0 && world.Tick != _tickAtStart && (_adding is not null || _placed.ToAsk.Count > 0);)
        {
            if (_adding is null && !TryAskForAdded(_placed.ToAsk[0]))
            {
                _placed.ToAsk.RemoveAt(0);
                continue;
            }
            left -= AddSome(left);
        }
        _toDraw.Clear();
        _placed.LetRespawn(_feet, _options.KeptAwake, _toDraw);
        foreach (PlacedThing thing in _toDraw)
        {
            world.Request(_map.States.DrawRespawn, new DrawRespawn(world.Entity, thing.Id, thing.RespawnChance));
        }
        _placed.FindReady(world, _loadedRegions);
        Wake(world, now);
        _placed.Make(world, _feet, _options.Awake, _loadedRegions, MostMadeInAStep, _madeAsleep);
        PutToSleep(world, now);
        int removed = 0;
        while (removed < _options.MostRemovedInAStep && _departures.TryTakeDue(now, out Departure due))
        {
            // What the game asked for comes first. If that is refused, they go in the next step.
            if (_sleepers.Contains(due.Who) && world.IsAskedToMove(due.Who))
            {
                _postponed.Add(due);
                continue;
            }
            SleeperAnswer answer = due.Reason == DepartureReason.Away && view.Exists(due.Who) ? AskSleeper(world, due.Who, now, ref removed) : SleeperAnswer.Goes;
            if (answer == SleeperAnswer.WaitsAnew)
            {
                _stillWaiting.Add(due.Who);
            }
            if (answer != SleeperAnswer.Goes)
            {
                continue;
            }
            if (view.Exists(due.Who) && !_removing.Contains(due.Who))
            {
                Remove(world, due, now);
                removed++;
            }
            _sleepers.Remove(due.Who);
            EndFights(due.Who);
        }
        _placed.DropNameTaken(view, _droppedLeft);
        foreach (LeftThingDropped dropped in _droppedLeft)
        {
            world.Request(_map.States.DropLeft, dropped);
        }
        if (removed > 0 || _placed.HasAskedLeft)
        {
            world.Request(_map.States.KeepTakenDown, new KeepTakenDown(world.Entity));
        }
        foreach (Departure due in _postponed)
        {
            _departures.Restore(due);
        }
        _postponed.Clear();
        // Somebody is near them and they wake in one of the next steps, the rest of their region or the room around them is still being made, or the room in
        // which they sleep is awake.
        // If nobody stays, they have waited anew.
        foreach (EntityId who in _stillWaiting)
        {
            _departures.Left(who, DelayAway(who), now, Roll(who, view.Tick));
        }
        _stillWaiting.Clear();
        _wakingOnce.Clear();
        Keep();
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

    private enum SleeperAnswer
    {
        Goes,

        /// <summary>It is asked about again after another delay.</summary>
        WaitsAnew,

        /// <summary>It is not asked about again before it was awake.</summary>
        SleepsOn,
    }

    // Whether somebody who has slept for long is removed now. The rooms that go with them are removed here.
    private SleeperAnswer AskSleeper(World world, EntityId who, double now, ref int removed)
    {
        WorldView view = world.View;
        if (_wakingOnce.Contains(who) || (TryGetFeet(view, who, out Vector3 at) && (_placed.IsInMissingVolume(at) || _placed.Waits(view, who, at))))
        {
            return SleeperAnswer.WaitsAnew;
        }
        // It would come back without its membership, and can leave the group while it sleeps.
        if (IsOfPlayersGroup(view, who) || !TryRemoveRoomsOf(world, who, now, ref removed))
        {
            return SleeperAnswer.WaitsAnew;
        }
        return _map.GetSpawners()?.MayLetGo(view, who) == false ? SleeperAnswer.SleepsOn : SleeperAnswer.Goes;
    }

    private void Remove(World world, Departure due, double now)
    {
        WorldView view = world.View;
        try
        {
            _options.Departing?.Invoke(view, due);
        }
        catch (Exception error)
        {
            _world.ReportFailure("What the game does before somebody is removed", due.Who, error);
        }
        if (due.Reason == DepartureReason.Away)
        {
            _placed.NoteLeaving(view, due.Who);
        }
        else if (view.TryGetName(due.Who, out DefinitionId name))
        {
            _placed.NoteGone(name);
        }
        world.Request(_map.States.TakeDown, new TakeDown(due.Who, now, due.Reason));
        world.Remove(due.Who);
        _removing.Add(due.Who);
    }

    /// <summary>Something that the regions asked to remove goes next.</summary>
    internal static void NoteRemoval(WorldView view, in TakeDown what) => view.PerWorld<Present>().Regions?.NoteLeft(view, what);

    private void NoteLeft(WorldView view, in TakeDown what)
    {
        _leaving.Add(what.Who);
        if (what.Reason == DepartureReason.Away)
        {
            _map.GetSpawners()?.GiveBack(_world, what.Who);
            _placed.NoteLeft(view, what.Who, what.At, IsDead(view, what.Who), DoAmountsLast(view, what.Who));
        }
    }

    internal static void NoteFreed(WorldView view, IReadOnlyList<DefinitionId> freed) => view.PerWorld<Present>().Regions?._placed.SetFreed(freed);

    internal static void NoteDrawn(WorldView view, DefinitionId name, bool respawns)
    {
        if (view.PerWorld<Present>().Regions is { } regions)
        {
            regions._placed.EndDraw(name, respawns);
            regions.KeepPlaced();
        }
    }

    internal static void NoteElsewhere(WorldView view, IReadOnlyList<DefinitionId> names, IReadOnlyList<DefinitionId> things)
    {
        if (view.PerWorld<Present>().Regions is { } regions)
        {
            foreach (DefinitionId name in names)
            {
                regions._placed.DropKept(name);
            }
            foreach (DefinitionId thing in things)
            {
                regions._placed.NoteGone(thing);
            }
            // A save right after this step would have them still.
            regions._placed.Keep(regions._world.Store, regions._world.Entity, regions._map.States);
        }
    }

    /// <summary>Whether a level places somebody, who may have been freed from it.</summary>
    internal static bool HasHome(WorldView view, EntityId who) =>
        view.TryGetName(who, out DefinitionId name) && view.PerWorld<Present>().Regions?._placed.HasPlaceFor(name) == true;

    /// <summary>Whether a name belongs to a thing of a level, loaded or not, to somebody who was freed from the levels, or to somebody who was left somewhere.</summary>
    internal static bool IsNameKept(WorldView view, DefinitionId name) => view.PerWorld<Present>().Regions?._placed.IsNameKept(name) == true;

    /// <summary>Somebody goes back to their level, and is removed next.</summary>
    internal static void NoteSentHome(WorldView view, EntityId who, DefinitionId name)
    {
        if (view.PerWorld<Present>().Regions is { } regions)
        {
            regions._placed.TakeBack(name);
            regions.NoteLeft(view, new TakeDown(who, Now(regions._world), DepartureReason.Away));
        }
    }

    /// <summary>All that the regions asked to remove or to make in this step is gone or there. A save after the step has to have what was taken down, and not what
    /// is there again.</summary>
    internal static void KeepRemoved(WorldView view)
    {
        if (view.PerWorld<Present>().Regions is { } regions)
        {
            regions._placed.TakeLandedLeft(view, regions._found);
            regions.LetBodiesGo(view, Now(regions._world), regions._found);
            regions._placed.Keep(regions._world.Store, regions._world.Entity, regions._map.States);
        }
    }

    /// <summary>Takes down for a save all that lasts of the things of the world, as if the regions had let go of them. The world goes on as it is.</summary>
    /// <param name="apart">Who is not among them, such as the party.</param>
    /// <param name="resets">Takes out of their records what a load resets, or null for nothing.</param>
    internal RegionRecords TakeRecords(IReadOnlyCollection<EntityId> apart, FactResets? resets = null)
    {
        WorldView view = _world.View;
        List<EntityId> things = [];
        view.FindPlaced(things, alsoAway: true);
        things.RemoveAll(thing => apart.Contains(thing) || IsCarried(view, thing));
        return _placed.TakeAll(view, things, apart, Now(_world), IsDead, DoAmountsLast, resets) with { Asked = [.. _asked] };
    }

    /// <summary>Those of the regions of a world, or null if it has none.</summary>
    internal static RegionRecords? TakeRecords(SaveScope scope) => scope.World.PerWorld<Present>().Regions?.TakeRecords(scope.Party, scope.Resets);

    /// <summary>The journeys in these regions, if the game has them.</summary>
    internal Journeys? Journeys { get; set; }

    internal static Refusal? CheckSaveOf(SaveScope scope) => scope.World.PerWorld<Present>().Regions?.Journeys?.CheckSave();

    /// <summary>Gives them to a new world, whose regions take them up when they are made.</summary>
    internal static void GiveRecords(World world, RegionStates states, RegionRecords records)
    {
        SetList(world.Store, world.Entity, states.Gone, [.. records.Gone]);
        SetList(world.Store, world.Entity, states.Lost, [.. records.Lost ?? []]);
        SetList(world.Store, world.Entity, states.Asked, [.. (records.Asked ?? []).Select(static region => new SavedAsked(region))]);
        SetList(world.Store, world.Entity, states.Changed, [.. records.Changed]);
        SetList(world.Store, world.Entity, states.Left, [.. records.Left]);
        SetList(world.Store, world.Entity, states.Freed, [.. records.Freed]);
    }

    // Without whoever sleeps there a room would seem empty, so it goes with the first of them and is made again after all that is placed in it. While it is
    // awake they sleep on. A spawner stays, since it knows its own and how many it has made.
    private bool TryRemoveRoomsOf(World world, EntityId who, double now, ref int removed)
    {
        WorldView view = world.View;
        view.FindVolumesOf(who, _rooms);
        for (int index = _rooms.Count - 1; index >= 0; index--)
        {
            EntityId room = _rooms[index];
            if (_removing.Contains(room) || view.GetVolume(room).Carrier != default || !_placed.IsPlaced(view, room) || Spawners.IsSpawner(view, room))
            {
                _rooms.RemoveAt(index);
            }
            else if (!_sleepers.Contains(room) || world.IsAskedToMove(room))
            {
                return false;
            }
        }
        foreach (EntityId room in _rooms)
        {
            Remove(world, new Departure(room, now, DepartureReason.Away), now);
            removed++;
            _departures.Forget(room);
            _sleepers.Remove(room);
            EndFights(room);
        }
        return true;
    }

    // Whoever is in the group of the player, by its roster or by somebody in it who keeps the world awake. A pack of enemies may be let go, or all that the party
    // has ever met would stay in memory.
    private bool IsOfPlayersGroup(WorldView view, EntityId who)
    {
        if (!view.TryGetGroup(who, out EntityId group) || Abilities.Abilities.IsMade(view, who))
        {
            return false;
        }
        if (view.FindParameters<RosterLimits>(group) is not null)
        {
            return true;
        }
        using RentedList<EntityId> members = new();
        view.FindMembers(group, members.List);
        return HasSource(members.List);
    }

    private bool HasSource(List<EntityId> members)
    {
        foreach (EntityId member in members)
        {
            if (_sources.ContainsKey(member))
            {
                return true;
            }
        }
        return false;
    }

    private bool IsDead(WorldView view, EntityId who) => _map.States.Life?.IsDead(view, who) == true;

    private DepartureDelay DelayAway(EntityId who) => AskDelay(_options.Away, "How long somebody waits asleep", who);

    private DepartureDelay DelayDead(EntityId who) => AskDelay(_options.Died, "How long a body stays", who);

    private DepartureDelay AskDelay(Func<WorldView, EntityId, DepartureDelay> question, string what, EntityId who)
    {
        DepartureDelay delay = Ask(question, what, who, DepartureDelay.Never);
        try
        {
            // A delay that is none throws here.
            return delay.IsNever || delay.GetSeconds(0) >= 0 ? delay : DepartureDelay.Never;
        }
        catch (ArgumentOutOfRangeException error)
        {
            _world.ReportFailure(what, who, error);
            return DepartureDelay.Never;
        }
    }

    private bool DoAmountsLast(WorldView view, EntityId who) => Ask(_options.AmountsLast, "Whether amounts last", who, !view.TryGetPlace(who, out _));

    // Much of it is asked while a removal lands, which an exception would leave half done. Then it is as in a game that does not say it.
    private T Ask<T>(Func<WorldView, EntityId, T> question, string what, EntityId who, T otherwise)
    {
        try
        {
            return question(_world.View, who);
        }
        catch (Exception error)
        {
            _world.ReportFailure(what, who, error);
            return otherwise;
        }
    }

    private NewEntity Make(WorldView view, PlacedThing thing, NewEntity made)
    {
        try
        {
            return _options.Making!(view, thing, made);
        }
        catch (Exception error)
        {
            view.TryFind(thing.Id, out EntityId present);
            _world.ReportFailure($"What the game makes of '{thing.Id}'", present, error);
            return made;
        }
    }

    // Whoever is made again dead has not died here, so their delay begins now.
    private void LetNewBodiesGo(WorldView view, double now)
    {
        _placed.TakeLanded(_world, _found);
        LetBodiesGo(view, now, _found);
    }

    private void LetBodiesGo(WorldView view, double now, List<EntityId> made)
    {
        foreach (EntityId who in made)
        {
            if (IsDead(view, who) && !_departures.IsScheduled(who))
            {
                _departures.Died(who, DelayDead(who), now, Roll(who, view.Tick));
            }
        }
        KeepDepartures();
    }

    // Who sleeps near a source wakes, as far as straight distance goes, and only on ground that is loaded.
    private void Wake(World world, double now)
    {
        WorldView view = world.View;
        int reach = (int)MathF.Ceiling(_options.Awake.Radius / _sleepers.CellSize);
        foreach (Vector3 feet in _feet)
        {
            (int x, int z) = _sleepers.CellOf(feet);
            for (int dx = -reach; dx <= reach; dx++)
            {
                for (int dz = -reach; dz <= reach; dz++)
                {
                    if (_sleepers.TryGetIn((x + dx, z + dz), out List<(EntityId Who, Vector3 At)>? there))
                    {
                        foreach ((EntityId who, Vector3 at) in there)
                        {
                            if (_options.Awake.Holds(feet, at) && _judged.Add(who) && IsToWakeNearSource(world, who) && !_placed.Waits(view, who, at))
                            {
                                _wakingOnce.Add(who);
                                _waking.Add(who);
                            }
                        }
                    }
                    _placed.LookNear(world, (x + dx, z + dz), feet, _options.Awake, _loadedRegions);
                }
            }
        }
        _judged.Clear();
        KeepFirstToWake(view, now);
        _askedToWake.Clear();
        // Not in the order in which they fell asleep, which no save has. Spawners come last, or one would make somebody where another is about to stand.
        _waking.Sort(static (one, other) => one.Value.CompareTo(other.Value));
        Return(world, areSpawners: false);
        Return(world, areSpawners: true);
        _waking.Clear();
    }

    // Whether a sleeper with a source near wakes, at the latest once the rest of their region is there. Whoever is in no piece waits for no ground, as they would not fall asleep there. What the
    // game asks of them comes first.
    private bool IsToWakeNearSource(World world, EntityId who) =>
        TryGetFeet(world.View, who, out Vector3 at) && (_placed.IsOnLoadedGround(world.View, who, at, _loadedRegions, out bool isInPiece) || !isInPiece) && !world.IsAskedToLeaveOrReturn(who);

    // Those in a fight with somebody awake, then the nearest. The others are found again in the next step.
    private void KeepFirstToWake(WorldView view, double now)
    {
        if (_waking.Count <= MostWokenInAStep)
        {
            return;
        }
        _wakingInOrder.Clear();
        foreach (EntityId who in _waking)
        {
            float distance = float.PositiveInfinity;
            if (TryGetFeet(view, who, out Vector3 at))
            {
                foreach (Vector3 feet in _feet)
                {
                    distance = Math.Min(distance, Vector3.DistanceSquared(feet, at));
                }
            }
            _wakingInOrder.Add((who, Spawners.IsSpawner(view, who), IsInFight(view, who, now), distance));
        }
        _wakingInOrder.Sort(static (one, other) =>
        {
            int order = one.IsSpawner.CompareTo(other.IsSpawner);
            order = order != 0 ? order : other.Fights.CompareTo(one.Fights);
            order = order != 0 ? order : one.Distance.CompareTo(other.Distance);
            return order != 0 ? order : one.Who.Value.CompareTo(other.Who.Value);
        });
        _waking.Clear();
        for (int index = 0; index < MostWokenInAStep; index++)
        {
            _waking.Add(_wakingInOrder[index].Who);
        }
    }

    private void Return(World world, bool areSpawners)
    {
        foreach (EntityId who in _waking)
        {
            if (!world.View.Exists(who) || Spawners.IsSpawner(world.View, who) != areSpawners)
            {
                continue;
            }
            if (TryGetFeet(world.View, who, out Vector3 at))
            {
                _askedToWake.Add((who, at));
            }
            _sleepers.Remove(who);
            world.Return(who);
            _departures.Returned(who);
        }
    }

    // Who is awake and beyond every source, or on ground that is not loaded, falls asleep, unless they fight somebody awake.
    private void PutToSleep(World world, double now)
    {
        // A loaded world gets its ground back before its first step, and a host may ask before that what it wants.
        if (_toBring.Count > 0 && world.Tick == _tickAtStart)
        {
            return;
        }
        WorldView view = world.View;
        view.FindPlaced(_found);
        _needed.Clear();
        foreach (EntityId thing in _found)
        {
            if (_sleepers.Contains(thing) || StaysAwake(view, thing, now, out Vector3 at, out bool isOnLoadedGround) || (isOnLoadedGround && IsNeededAwake(view, thing, now)))
            {
                continue;
            }
            world.Leave(thing, staysInVolumes: true);
            _sleepers.Add(thing, at);
            _departures.Left(thing, DelayAway(thing), now, Roll(thing, view.Tick));
        }
    }

    // By itself, whoever else needs it.
    private bool StaysAwake(WorldView view, EntityId thing, double now, out Vector3 at, out bool isOnLoadedGround)
    {
        isOnLoadedGround = false;
        if (_sources.ContainsKey(thing) || _keptByThemselves.Contains(thing) || IsCarried(view, thing) || !TryGetFeet(view, thing, out at))
        {
            at = default;
            return true;
        }
        isOnLoadedGround = _placed.IsOnLoadedGround(view, thing, at, _loadedRegions, out bool isInPiece);
        return !isInPiece || (isOnLoadedGround && _options.KeptAwake.HoldsFromAny(_feet, at)) || IsInFight(view, thing, now);
    }

    // A volume sleeps after those in it, so that nobody has to enter it again when it wakes, and so does whoever carries one.
    private bool IsNeededAwake(WorldView view, EntityId thing, double now)
    {
        if (view.IsVolume(thing))
        {
            view.FindInside(thing, _insiders);
            foreach (EntityId who in _insiders)
            {
                if (!_sleepers.Contains(who))
                {
                    return true;
                }
            }
            return false;
        }
        if (!_needed.ContainsKey(thing))
        {
            FindNeeded(view, thing, now);
        }
        return _needed[thing] == true;
    }

    // Two may be in the volumes of each other, so only somebody who stays awake by themselves counts, also through the volumes of others.
    // Each is looked at once in an update, however many volumes they are in.
    private void FindNeeded(WorldView view, EntityId first, double now)
    {
        _carriers.Clear();
        _carriers.Add(first);
        _needed.Add(first, false);
        for (int index = 0; index < _carriers.Count; index++)
        {
            EntityId carrier = _carriers[index];
            view.FindCarriedVolumes(carrier, _carried);
            foreach (EntityId volume in _carried)
            {
                view.FindInside(volume, _insiders);
                foreach (EntityId who in _insiders)
                {
                    if (_sleepers.Contains(who))
                    {
                        continue;
                    }
                    if (!_needed.TryGetValue(who, out bool? isAwake))
                    {
                        isAwake = StaysAwake(view, who, now, out _, out bool isOnLoadedGround) ? true : isOnLoadedGround ? false : null;
                        _needed.Add(who, isAwake);
                        if (isAwake == false)
                        {
                            _carriers.Add(who);
                        }
                    }
                    if (isAwake == true)
                    {
                        Need(carrier);
                    }
                }
            }
        }
        while (_newlyNeeded.TryPop(out EntityId who))
        {
            view.FindVolumesOf(who, _carried);
            foreach (EntityId volume in _carried)
            {
                Need(view.GetVolume(volume).Carrier);
            }
        }
    }

    private void Need(EntityId carrier)
    {
        if (_needed.TryGetValue(carrier, out bool? isNeeded) && isNeeded == false)
        {
            _needed[carrier] = true;
            _newlyNeeded.Push(carrier);
        }
    }

    // Held items and carried volumes go with whoever has them.
    private static bool IsCarried(WorldView view, EntityId thing) =>
        (view.IsItem(thing) && view.TryGetHolder(thing, out _)) || (view.IsVolume(thing) && view.GetVolume(thing).Carrier != default);

    private void SetSource(int source, Vector3 at, int region, SourceRank rank = SourceRank.Follows)
    {
        _regions.SetSource(source, at, region, rank);
        _feet.Add(at);
    }

    private SourceRank RankOf(WorldView view, EntityId who) =>
        _map.NumbersApart.Count == 0 ? SourceRank.Follows
        : view.IsAway(who) && !view.KeepsBonds(who) ? SourceRank.Away
        : view.TryGetGroup(who, out EntityId group) && view.GetLeader(group) == who ? SourceRank.Leads
        : SourceRank.Follows;

    /// <summary>Whether a source that does not come along stands in a region that is never there together with another one.</summary>
    /// <param name="region">The one to be there.</param>
    /// <param name="travellers">Who leaves where they stand.</param>
    /// <param name="who">Who stands in the way, or the default for a place.</param>
    /// <param name="held">The region where they stand.</param>
    internal bool IsHeldApart(string region, IReadOnlyCollection<EntityId> travellers, out EntityId who, out string held)
    {
        int number = RegionNumber(region);
        foreach (EntityId source in _sources.Keys)
        {
            if (!travellers.Contains(source) && _world.View.Exists(source) && RankOf(_world.View, source) != SourceRank.Away && _follower.TryGet(source, out int own) && _map.AreApart(own, number))
            {
                (who, held) = (source, _map.GetRegionName(own));
                return true;
            }
        }
        who = default;
        foreach (int own in _placeRegions.Values)
        {
            if (own >= 0 && _map.AreApart(own, number))
            {
                held = _map.GetRegionName(own);
                return true;
            }
        }
        held = "";
        return false;
    }

    internal bool HasRegionsApart => _map.NumbersApart.Count > 0;

    /// <summary>Stops listening to the world and takes the ground of the pieces out of it. What was made in the regions stays.</summary>
    public void Dispose()
    {
        foreach (IDisposable listener in _listeners)
        {
            listener.Dispose();
        }
        _listeners.Clear();
        if (!_isDisposed)
        {
            if (_world.View.PerWorld<Present>() is { } present && present.Regions == this)
            {
                present.Regions = null;
            }
            _map.RemovePieces(_pieces);
            _isDisposed = true;
        }
    }

    [NoAllocation]
    private static double Now(World world) => world.Tick / (double)world.TicksPerSecond;

    // From the serial and the tick, so that it is the same after a load, and needs nothing in a save.
    private static double Roll(EntityId who, long tick)
    {
        ulong mixed = (who.Value * 0x9E3779B97F4A7C15UL) ^ ((ulong)tick * 0xBF58476D1CE4E5B9UL);
        mixed ^= mixed >> 31;
        return (mixed % 10_000) / 9_999.0;
    }

    internal static bool TryGetFeet(WorldView view, EntityId who, out Vector3 feet)
    {
        if (view.TryGetPlace(who, out Navigation.NavigationPlace place) || view.TryGetGround(who, out place))
        {
            feet = place.Position;
            return true;
        }
        if (view.IsVolume(who))
        {
            feet = view.GetVolume(who).Position;
            return true;
        }
        feet = default;
        return false;
    }

    private void Forget(int source) => _regions.RemoveSource(source);

    private int RegionNumber(string region)
    {
        int number = _map.FindRegion(region);
        return number >= 0 ? number : throw new ArgumentException($"No piece lies in a region '{region}'.", nameof(region));
    }

    private bool IsInFight(WorldView view, EntityId who, double now)
    {
        EntityId target = Ask(_options.TargetOf, "Whom somebody fights", who, otherwise: default);
        if (target != default && IsAwake(view, target))
        {
            return true;
        }
        if (_fights.TryGetValue(who, out Dictionary<EntityId, double>? others))
        {
            foreach ((EntityId other, double at) in others)
            {
                if (now - at <= _options.FightSeconds && IsAwake(view, other))
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool IsAwake(WorldView view, EntityId who) => view.Exists(who) && !view.IsAway(who);

    private void Listen(World world)
    {
        _listeners.Add(world.Events.Listen<Died>(happened => Tell(happened.Event.Who, DepartureReason.Died)));
        _listeners.Add(world.Events.Listen<Revived>(happened => Tell(happened.Target, DepartureReason.Away)));
        // Also what the game or a journey brought back, which then counts as awake like anything else.
        _listeners.Add(world.Events.Listen<Returned>(happened =>
        {
            if (_sleepers.Contains(happened.Event.Entity))
            {
                _sleepers.Remove(happened.Event.Entity);
                _departures.Returned(happened.Event.Entity);
                KeepDepartures();
            }
        }));
        _listeners.Add(world.Events.Listen<BodyPut>(happened =>
        {
            EntityId who = happened.Event.Body;
            if (_sleepers.Contains(who) && TryGetFeet(world.View, who, out Vector3 at))
            {
                _sleepers.Move(who, at);
            }
        }));
        _listeners.Add(world.Events.Listen<MemberLeft>(happened => WarnOfReturn(happened.Event)));
        _listeners.Add(world.Events.Listen<PlatformMoved>(happened => _sleepers.Follow(happened.Event)));
        // The game sent away who slept here, so it is for the game to bring them back.
        _listeners.Add(world.Events.Listen<Left>(happened =>
        {
            EntityId who = happened.Event.Entity;
            if (_madeAsleep.Remove(who))
            {
                TakeInMade(who);
                return;
            }
            if (!happened.Event.StaysInVolumes && _sleepers.Contains(who))
            {
                _sleepers.Remove(who);
                _departures.Returned(who);
                KeepDepartures();
            }
        }));
        _listeners.Add(world.Events.Listen<Named>(happened => _placed.Forget(happened.Event.Who)));
        _listeners.Add(world.Events.Listen<Removed>(happened =>
        {
            Removed removed = happened.Event;
            // At once, as a save does not have them. Whoever falls asleep next would otherwise come elsewhere in the list than after a load.
            _sleepers.Remove(removed.Entity);
            _departures.Forget(removed.Entity);
            if (_world.Store.Exists(removed.Entity))
            {
                _world.Store.Clear(removed.Entity, _map.States.Departure);
            }
            _placed.Forget(removed.Entity);
            if (_leaving.Contains(removed.With == default ? removed.Entity : removed.With))
            {
                _placed.LetGo(removed.Name, removed.Entity);
            }
            else if (_placed.NoteGone(removed.Name))
            {
                KeepPlaced();
            }
        }));
        _listeners.Add(world.Events.Listen<ItemMoved>(happened =>
        {
            ItemMoved moved = happened.Event;
            // One that slept on the ground belongs to its holder now, or lies elsewhere and is awake. Of a pile the rest sleeps on.
            bool hasLeftItsPlace = _sleepers.Contains(moved.Item) && (world.View.TryGetHolder(moved.Item, out _) || !world.View.IsAway(moved.Item));
            if (hasLeftItsPlace)
            {
                _sleepers.Remove(moved.Item);
                _departures.Returned(moved.Item);
                KeepDepartures();
            }
            bool isTaken = moved.From == default && moved.To != default && moved.Became == moved.Item;
            if (isTaken && _placed.NoteGone(moved.Name))
            {
                KeepPlaced();
            }
        }));
        _listeners.Add(world.Events.Listen<Harmed>(happened =>
        {
            HarmContext context = happened.Event.Outcome.Context;
            if (context.Source != default && context.Source != context.Target)
            {
                double at = happened.Tick / (double)world.TicksPerSecond;
                NoteFight(context.Target, context.Source, at);
                NoteFight(context.Source, context.Target, at);
                KeepFights(context.Target);
                KeepFights(context.Source);
            }
        }));
    }

    // It sleeps from the start, as if somebody had been near and gone.
    private void TakeInMade(EntityId who)
    {
        WorldView view = _world.View;
        if (!view.Exists(who) || !TryGetFeet(view, who, out Vector3 at))
        {
            return;
        }
        _sleepers.Add(who, at);
        // The delay of the dead begins with the next update.
        if (IsDead(view, who))
        {
            return;
        }
        _departures.Left(who, DelayAway(who), Now(_world), Roll(who, view.Tick));
        KeepDepartures();
    }

    private void Tell(EntityId who, DepartureReason reason)
    {
        if (reason == DepartureReason.Died)
        {
            _departures.Died(who, DelayDead(who), Now(_world), Roll(who, _world.Tick));
        }
        else
        {
            _departures.Revived(who);
        }
        KeepDepartures();
    }

    private void KeepFights(EntityId who)
    {
        if (_isKept && _world.View.Exists(who) && _fights.TryGetValue(who, out Dictionary<EntityId, double>? others))
        {
            SetFights(_world.Store, who, others);
        }
    }

    private void SetFights(EntityStore store, EntityId who, Dictionary<EntityId, double> others)
    {
        _keptFights.Clear();
        foreach ((EntityId other, double at) in others)
        {
            _keptFights.Add(new SavedFight(new WeakId(other), at));
        }
        _keptFights.Sort(static (one, other) => one.Other.Target.Value.CompareTo(other.Other.Target.Value));
        SetList(store, who, _map.States.Fights, CollectionsMarshal.AsSpan(_keptFights));
    }

    // All that a save needs is in the world, so that a save is one thing. What changed is written at once, between steps, so that a save
    // is never behind, and only what differs. Fights are written where they change, since there can be many.
    private void Keep()
    {
        KeepSources();
        KeepFollowed();
        KeepDepartures();
        KeepPlaced();
        KeepLoaded();
        KeepPlaces();
    }

    private void KeepSources()
    {
        _flagged.Clear();
        foreach (EntityId who in _sources.Keys)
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
        if (!_isKept)
        {
            return;
        }
        EntityStore store = _world.Store;
        Fill(_kept, store.With(flag));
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

    private void KeepDepartures()
    {
        if (!_isKept)
        {
            return;
        }
        EntityStore store = _world.Store;
        StateKind<SavedDeparture> kind = _map.States.Departure;
        _departures.TakeChanged(_kept);
        foreach (EntityId who in _kept)
        {
            if (store.Exists(who) && (!_departures.IsScheduled(who) || !_world.View.Exists(who)))
            {
                store.Clear(who, kind);
            }
        }
        foreach (EntityId who in _kept)
        {
            if (!_departures.TryGet(who, out Departure departure) || _world.IsGone(who))
            {
                continue;
            }
            // Whoever waits to land gets theirs once they are there.
            if (!_world.View.Exists(who))
            {
                _departures.MarkChanged(who);
            }
            else
            {
                SavedDeparture now = new(departure.At, departure.Reason);
                if (!store.TryGet(who, kind, out SavedDeparture saved) || saved != now)
                {
                    store.Set(who, kind, now);
                }
            }
        }
    }

    private void KeepPlaced()
    {
        if (_isKept)
        {
            _placed.Keep(_world.Store, _world.Entity, _map.States);
        }
    }

    private void KeepPlaces()
    {
        if (!_isKept)
        {
            return;
        }
        _keptPlaceSources.Clear();
        foreach ((string name, int source) in _placeSources)
        {
            _keptPlaceSources.Add((source, name));
        }
        _keptPlaceSources.Sort(static (one, other) => one.Source.CompareTo(other.Source));
        _keptPlaces.Clear();
        foreach ((int source, string name) in _keptPlaceSources)
        {
            int region = _placeRegions.GetValueOrDefault(source, -1);
            _keptPlaces.Add(new SavedPlace(name, _places[source], region < 0 ? null : _map.GetRegionName(region)));
        }
        SetList(_world.Store, _world.Entity, _map.States.Places, CollectionsMarshal.AsSpan(_keptPlaces));
    }

    // The regions that are loaded come before those still waiting to be brought, where a number would be in both.
    private void KeepLoaded()
    {
        if (!_isKept)
        {
            return;
        }
        _keptRegionNumbers.Clear();
        foreach (int number in _loadedRegions)
        {
            _keptRegionNumbers.Add((number, 0, _regions.TryGetBeyondSince(number, out double since) ? since : null));
        }
        foreach ((int number, double? since) in _toBring)
        {
            _keptRegionNumbers.Add((number, 1, since));
        }
        _keptRegionNumbers.Sort(static (one, other) => one.Number != other.Number ? one.Number.CompareTo(other.Number) : one.Waiting.CompareTo(other.Waiting));
        _keptRegions.Clear();
        foreach ((int number, int _, double? since) in _keptRegionNumbers)
        {
            _keptRegions.Add(new SavedRegion(_map.GetRegionName(number), since, _placed.IsBeingMade(number)));
        }
        SetList(_world.Store, _world.Entity, _map.States.Loaded, CollectionsMarshal.AsSpan(_keptRegions));
    }

    internal static void SetList<T>(EntityStore store, EntityId entity, ListKind<T> kind, ReadOnlySpan<T> values)
        where T : struct
    {
        int count = 0;
        bool isSame = true;
        foreach (ListEntry<T> entry in store.Entries(entity, kind))
        {
            if (count >= values.Length || !EqualityComparer<T>.Default.Equals(entry.Value, values[count]))
            {
                isSame = false;
                break;
            }
            count++;
        }
        if (!isSame || count != values.Length)
        {
            store.ReplaceAll(entity, kind, values);
        }
    }

    private static void Fill(List<EntityId> all, EntityStore.EntitiesWith entities)
    {
        all.Clear();
        foreach (EntityId entity in entities)
        {
            all.Add(entity);
        }
    }

    // A save counts no region as loaded: the host brings again those of RegionsToBring, and each goes on waiting where it was.
    private void Restore(World world)
    {
        RegionStates states = _map.States;
        EntityStore store = world.Store;
        _sleepers.Restore();
        foreach (EntityId who in store.With(states.Source))
        {
            AddSource(who);
        }
        foreach (EntityId who in store.With(states.Followed))
        {
            _followed.Add(who);
        }
        _follower.Restore();
        foreach (EntityId who in store.With(states.Departure))
        {
            SavedDeparture saved = store.Get(who, states.Departure);
            _departures.Restore(new Departure(who, saved.At, saved.Reason));
        }
        foreach (EntityId who in store.With(states.Fights))
        {
            foreach (ListEntry<SavedFight> fight in store.Entries(who, states.Fights))
            {
                NoteFight(who, fight.Value.Other.Target, fight.Value.At);
            }
        }
        // All of them, also those that are not loaded, since something of theirs may lie in another one.
        foreach (ListEntry<SavedAsked> asked in store.Entries(world.Entity, states.Asked))
        {
            _asked.Add(asked.Value.Region);
        }
        foreach (int number in _asked.Select(_map.FindRegion).Where(number => number >= 0 && _options.AddedThings is not null))
        {
            if (TryAskForAdded(number))
            {
                AddSome(int.MaxValue);
            }
        }
        _placed.Restore(world, states);
        foreach (ListEntry<SavedPlace> place in store.Entries(world.Entity, states.Places))
        {
            SetSource(place.Value.Name, place.Value.At);
            if (place.Value.Region is { } region && _map.FindRegion(region) is >= 0 and int number)
            {
                _placeRegions[_placeSources[place.Value.Name]] = number;
            }
        }
        List<EntityId> keepers = [];
        world.View.FindRules<KeepsAwake>(keepers);
        keepers.ForEach(AddKeeper);
        foreach (ListEntry<SavedRegion> region in store.Entries(world.Entity, states.Loaded))
        {
            int number = _map.FindRegion(region.Value.Name);
            if (number >= 0)
            {
                _toBring[number] = region.Value.BeyondSince;
                _regions.Expect(number);
                if (region.Value.IsBeingMade)
                {
                    _placed.BeginToMake(world.View, number);
                }
            }
        }
    }

    // A game that does not ask for it sees the fault only when somebody comes to the place in the level, or after a load.
    private void WarnOfReturn(in MemberLeft left)
    {
        WorldView view = _world.View;
        if (!view.Exists(left.Who) || IsDead(view, left.Who) || !_placed.IsOfLevel(view, left.Who))
        {
            return;
        }
        List<EntityId> members = [];
        view.FindMembers(left.Group, members);
        if (HasSource(members) && view.TryGetName(left.Who, out DefinitionId name))
        {
            _world.Warn($"'{name}' has left the party and still belongs to their level, so they will be back at their place there. Ask for RegionMap.FreeFromLevels as somebody joins.");
        }
    }

    private void NoteFight(EntityId one, EntityId other, double at)
    {
        if (!_fights.TryGetValue(one, out Dictionary<EntityId, double>? others))
        {
            _fights.Add(one, others = _freeFights.TryPop(out Dictionary<EntityId, double>? free) ? free : []);
        }
        others[other] = at;
    }

    private void EndFights(EntityId who)
    {
        if (_fights.Remove(who, out Dictionary<EntityId, double>? others))
        {
            others.Clear();
            _freeFights.Push(others);
            if (_isKept && _world.Store.Exists(who))
            {
                SetList(_world.Store, who, _map.States.Fights, ReadOnlySpan<SavedFight>.Empty);
            }
        }
    }

    private void DropOldFights(double now)
    {
        foreach ((EntityId who, Dictionary<EntityId, double> others) in _fights)
        {
            int before = others.Count;
            foreach ((EntityId other, double at) in others)
            {
                if (now - at > _options.FightSeconds)
                {
                    others.Remove(other);
                }
            }
            if (others.Count == 0)
            {
                _endedFights.Add(who);
            }
            else if (others.Count < before)
            {
                KeepFights(who);
            }
        }
        foreach (EntityId who in _endedFights)
        {
            EndFights(who);
        }
        _endedFights.Clear();
    }
}
