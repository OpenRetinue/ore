// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Physics;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Regions;

/// <summary>What the levels place in a world of regions: where it is made, when it is made again, and what is gone for good.</summary>
internal sealed partial class PlacedThings
{
    // What a level places, or what was left somewhere and no level places.
    private sealed class Placed(DefinitionId name, Vector3 at, bool isVolume, int index, int region)
    {
        public Placed(PlacedThing thing, int index, int region)
            : this(thing.Id, thing.At, thing.IsVolume, index, region) => Thing = thing;

        /// <summary>What the level says of it, or null if no level places it.</summary>
        public PlacedThing? Thing { get; }

        /// <summary>What was taken down of it, if no level places it.</summary>
        public SavedLeft Left { get; init; }

        /// <summary>How many things are made with it.</summary>
        public int HeldCount { get => Thing is null ? field : Thing.What?.Definition.Holds.Count ?? 0; init; }

        /// <summary>Whether it can be inside a volume.</summary>
        public bool HasBody { get => Thing is null ? field : Thing.What?.Definition.Body is not null; init; }

        /// <summary>Whether it was dead when it was left. Of what a level places, its change says so.</summary>
        public bool WasDead { get; init; }

        /// <summary>Whether content gives it a <see cref="Hidden"/>, once that was asked for.</summary>
        public bool? IsGivenHidden { get; set; }

        /// <summary>Its name in the world, or the default for something that was left without one.</summary>
        public DefinitionId Name { get; } = name;

        public bool IsVolume { get; } = isVolume;

        /// <summary>Its place among all. What is made in the same step is made in this order.</summary>
        public int Index { get; } = index;

        /// <summary>The region of where its level places it or where it was left, or less than 0 if that is in none.</summary>
        public int FirstRegion { get; } = region;

        /// <summary>Where it is made, which is elsewhere for a body or an item that was left there.</summary>
        public Vector3 At { get; set; } = at;

        /// <summary>The region that it is made in, or less than 0 if it stands in none.</summary>
        public int Region { get; set; } = region;

        /// <summary>What was last found or asked for with its name, until the regions have removed it.</summary>
        public EntityId Is { get; set; }

        /// <summary>The tick in which it was asked for last, or less than 0 if it was not since the regions removed it. If nothing came of that, it was refused.</summary>
        public long AskedAt { get; set; } = -1;

        /// <summary>Whether it could not be made since its region came. It counts as refused until the region comes again.</summary>
        public bool HasFailed { get; set; }

        /// <summary>Whether the regions have asked to remove it.</summary>
        public bool IsLeaving { get; set; }

        public long LookedAt { get; set; } = -1;

        /// <summary>The space of a volume as its level places it, once it was asked for.</summary>
        public Volume? Space { get; set; }
    }

    private enum Presence
    {
        Missing,
        Asked,
        There,

        /// <summary>Gone for good, or refused.</summary>
        Gone,
    }

    // How far a placed thing may be from where it was placed and still count in the piece that its content names.
    private const float PlacedMeters = 0.5f;

    private readonly RegionMap _map;
    private readonly Levels _levels;
    private readonly ISpatialIndex _pieces;
    private readonly Func<Vector3, (int X, int Z)> _cellOf;
    private readonly Func<WorldView, PlacedThing, NewEntity, NewEntity>? _making;
    private readonly Dictionary<(int X, int Z), List<Placed>> _cells = [];
    private readonly NamedEntries<DefinitionId> _gone = new(static name => name);

    // Of those that are gone, the ones that could have come again and were not drawn.
    private readonly NamedEntries<DefinitionId> _lost = new(static name => name);

    // They belong to no level any more, so whatever their level says of coming again does not hold for them.
    private readonly HashSet<DefinitionId> _freed = [];

    // The same in their order, always a new one, since saves have it.
    private DefinitionId[] _freedInOrder = [];
    private readonly List<PlacedThing> _respawning = [];

    private readonly Dictionary<DefinitionId, Placed> _byName = [];
    private readonly Dictionary<int, List<Placed>> _byRegion = [];

    private static readonly List<Placed> Nothing = [];

    // Which of them something is, or null for what no level places. It is asked in each step, and names are slow to look up.
    private readonly Dictionary<EntityId, Placed?> _byEntity = [];

    // The regions that came and of which not everything is there yet.
    private readonly HashSet<int> _beingMade = [];
    private readonly List<int> _done = [];
    private readonly List<(Placed Thing, float Distance)> _missing = [];
    private readonly List<Placed> _placedIn = [];

    // The volumes of this step that are still to be made, also those that were asked for in it.
    private readonly List<Placed> _missingVolumes = [];
    private readonly Func<WorldView, EntityId, bool> _lasts;
    private readonly Action<string, EntityId, Exception> _report;

    /// <param name="map">The pieces and regions.</param>
    /// <param name="levels">What the levels place.</param>
    /// <param name="pieces">The index that the pieces were added to.</param>
    /// <param name="cellOf">The cell of a place, in which <see cref="LookNear"/> looks.</param>
    /// <param name="making">Changes what is made, as in <see cref="RegionOptions.Making"/>.</param>
    /// <param name="lasts">Whether something that no level places is made again where it was left.</param>
    /// <param name="report">Reports what failed, of whom, and why.</param>
    public PlacedThings(
        RegionMap map, Levels levels, ISpatialIndex pieces, Func<Vector3, (int X, int Z)> cellOf, Func<WorldView, PlacedThing, NewEntity, NewEntity>? making,
        Func<WorldView, EntityId, bool> lasts, Action<string, EntityId, Exception> report)
    {
        (_map, _levels, _pieces, _cellOf, _making, _lasts, _report) = (map, levels, pieces, cellOf, making, lasts, report);
        foreach (PlacedThing thing in levels.All)
        {
            Take(thing, FindRegionOf(thing));
        }
    }

    private Placed Take(PlacedThing thing, int region)
    {
        Placed placed = new(thing, _byName.Count, region);
        _byName.Add(thing.Id, placed);
        if (thing.ResetsOnLoad)
        {
            ShareAgain(thing.Id);
        }
        if (thing.Respawns)
        {
            _respawning.Add(thing);
        }
        List(placed);
        return placed;
    }

    /// <summary>The regions that came and for which the game is still to be asked what it adds, in the order in which they came. None of them counts as ready.</summary>
    public List<int> ToAsk { get; } = [];

    /// <summary>Has the game asked what it adds to a region before all of it is there.</summary>
    public void AskFor(int region)
    {
        ToAsk.Add(region);
        _beingMade.Add(region);
    }

    /// <summary>Why something that the game adds cannot stand in a region, or null if it can.</summary>
    /// <param name="view">Reads the state.</param>
    /// <param name="thing">What it adds.</param>
    /// <param name="region">The region.</param>
    /// <param name="isAgain">Whether this world was asked for the region before it was saved, so that the thing may be in it.</param>
    public string? FindFaultOfAdded(WorldView view, PlacedThing thing, int region, bool isAgain)
    {
        if (_byName.ContainsKey(thing.Id) || (!isAgain && (IsNameKept(thing.Id) || view.TryFind(thing.Id, out _))))
        {
            return "There is something with this name already.";
        }
        if (_levels.FindFaultOfAdded(thing) is { } fault)
        {
            return fault;
        }
        if (thing.Piece is { } piece)
        {
            int number = _map.FindPiece(piece.Id);
            return number < 0 || _map.RegionOf(number) != region || !_map.GetPiece(number).HoldsOnGround(thing.At) ? $"It does not stand in '{piece.Id}' as a piece of this region." : null;
        }
        return _map.FindRegionAt(thing.At, region, _pieces, out bool isInOne) == region && isInOne ? null : "It stands in no piece of this region.";
    }

    /// <summary>Adds something of the game to a region, after all that is there.</summary>
    public void Add(WorldView view, PlacedThing thing, int region)
    {
        Placed placed = Take(thing, region);
        placed.Is = view.TryFind(thing.Id, out EntityId known) ? known : default;
        _byEntity.Remove(placed.Is);
        if (_changed.TryGet(thing.Id, out SavedChange change))
        {
            Put(placed, change.Lies?.At ?? thing.At);
        }
    }

    private void List(Placed placed)
    {
        if (placed.Region >= 0)
        {
            (int X, int Z) cell = _cellOf(placed.At);
            Insert(_cells.TryGetValue(cell, out List<Placed>? there) ? there : _cells[cell] = [], placed);
            Insert(_byRegion.TryGetValue(placed.Region, out List<Placed>? inRegion) ? inRegion : _byRegion[placed.Region] = [], placed);
        }

        static void Insert(List<Placed> all, Placed placed)
        {
            int index = all.Count;
            while (index > 0 && all[index - 1].Index > placed.Index)
            {
                index--;
            }
            all.Insert(index, placed);
        }
    }

    // Has it made there from now on.
    private void Put(Placed placed, Vector3 at)
    {
        if (placed.At == at)
        {
            return;
        }
        Unlist(placed);
        placed.At = at;
        int region = _map.FindRegionAt(at, placed.FirstRegion, _pieces, out bool isInOne);
        placed.Region = isInOne && at != placed.Thing!.At ? region : placed.FirstRegion;
        List(placed);
    }

    private void Unlist(Placed placed)
    {
        if (placed.Region >= 0)
        {
            _cells[_cellOf(placed.At)].Remove(placed);
            _byRegion[placed.Region].Remove(placed);
        }
    }

    /// <summary>Whether a level places somebody and has them again if they are left somewhere.</summary>
    public bool IsOfLevel(WorldView view, EntityId who) => Find(view, who) is { } placed && !IsGone(placed);

    public void SetFreed(IEnumerable<DefinitionId> freed)
    {
        DefinitionId[] before = _freedInOrder;
        _freed.Clear();
        _freed.UnionWith(freed);
        _freedInOrder = [.. _freed.OrderBy(static name => name.Value, StringComparer.Ordinal)];
        // Whether they reset may have changed.
        foreach (DefinitionId name in before.Concat(_freedInOrder))
        {
            ShareAgain(name);
        }
    }

    /// <summary>Whether a level places somebody with this name.</summary>
    public bool HasPlaceFor(DefinitionId name) => _byName.TryGetValue(name, out Placed? placed) && placed.Thing is not null;

    public bool IsNameKept(DefinitionId name) => _freed.Contains(name) || FindNamed(name) is not null;

    /// <summary>Lets the level that places a name make it again.</summary>
    public void TakeBack(DefinitionId name) => RemoveFromGone(name);

    private void RemoveFromGone(DefinitionId name)
    {
        _lost.Remove(name);
        _gone.Remove(name);
    }

    /// <summary>The names that are not to be made again.</summary>
    public IReadOnlySet<DefinitionId> Gone => _gone.Names;

    /// <summary>
    /// Whether something stands on ground that is loaded. A placed thing that stands where it was placed goes by the region it is made in. Of anything else nobody
    /// keeps where it came from, so where pieces of several regions hold the place, one that is loaded is enough.
    /// </summary>
    /// <param name="view">Reads the state.</param>
    /// <param name="thing">What stands there.</param>
    /// <param name="at">Where it stands.</param>
    /// <param name="loadedRegions">The regions whose ground is there.</param>
    /// <param name="isInPiece">Whether it stands in a piece at all.</param>
    public bool IsOnLoadedGround(WorldView view, EntityId thing, Vector3 at, HashSet<int> loadedRegions, out bool isInPiece)
    {
        if (Find(view, thing) is { } placed && Vector3.Distance(placed.At, at) <= PlacedMeters)
        {
            isInPiece = placed.Region >= 0;
            return isInPiece && loadedRegions.Contains(placed.Region);
        }
        return _map.IsInOneOf(loadedRegions, at, _pieces, out isInPiece);
    }

    private Placed? Find(WorldView view, EntityId thing)
    {
        if (!_byEntity.TryGetValue(thing, out Placed? placed))
        {
            placed = view.TryGetName(thing, out DefinitionId name) ? _byName.GetValueOrDefault(name) : null;
            _byEntity.Add(thing, placed);
        }
        return placed is not null && view.TryGetName(thing, out _) ? placed : null;
    }

    /// <summary>Whether a level places something.</summary>
    public bool IsPlaced(WorldView view, EntityId thing) => Find(view, thing) is not null;

    /// <summary>Something is gone from the world.</summary>
    public void Forget(EntityId thing) => _byEntity.Remove(thing);

    /// <summary>The regions have removed something, which can be made again, or was already in that step.</summary>
    public void LetGo(DefinitionId name, EntityId who)
    {
        if (_byName.TryGetValue(name, out Placed? placed) && placed.Is == who)
        {
            (placed.Is, placed.AskedAt, placed.IsLeaving) = (default, -1, false);
        }
    }

    /// <summary>Whether something with this name that is not in the world is made when somebody comes near, now or later.</summary>
    public bool WillBeMade(WorldView view, DefinitionId name) => FindNamed(name) is { } placed && WillBeMade(view, placed);

    private bool WillBeMade(WorldView view, Placed placed) =>
        placed.Region >= 0 && !placed.HasFailed && !IsGone(placed) && (placed.IsLeaving || placed.AskedAt >= view.Tick - 1 || (placed.Is == default && placed.AskedAt < 0));

    /// <summary>Finds where something with this name that <see cref="WillBeMade(WorldView, DefinitionId)"/> is made, unless it is dead.</summary>
    public bool TryFindPlaceKept(WorldView view, DefinitionId name, out NamedPlace place)
    {
        place = default;
        if (FindNamed(name) is not { } placed || !WillBeMade(view, placed) || WasDead(placed) || (placed.IsVolume && !HasSpace(placed)))
        {
            return false;
        }
        place = new(name, default, placed.IsVolume ? SpaceOf(placed).Position : placed.At, _map.GetRegionName(placed.Region), WasHidden(placed));
        return true;
    }

    // What is kept says only what differs from the content.
    private bool WasHidden(Placed placed)
    {
        bool isHidden = placed.IsGivenHidden ??= placed.Thing is { } thing ? _levels.HasRule<Hidden>(thing)
            : _levels.FindDefinition(placed.Left.Thing.Read())?.Rules.Values.Any(static rule => rule is Hidden) == true;
        IReadOnlyList<RecordedRule> kept = FindKept(placed.Name)?.Rules ?? [];
        for (int index = 0; index < kept.Count; index++)
        {
            if (kept[index].Name == HiddenRule.Name)
            {
                if (!kept[index].HasEnded)
                {
                    return true;
                }
                isHidden = false;
            }
        }
        return isHidden;
    }

    // Whoever was left with the name of a thing of a level is gone from their place there.
    private Placed? FindNamed(DefinitionId name) => _leftByName.GetValueOrDefault(name) ?? _byName.GetValueOrDefault(name);

    /// <summary>Whether something that is not alive in the world is never made alive again.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="isDeadHere">Whether it is in the world, dead.</param>
    public bool IsGone(DefinitionId name, bool isDeadHere) => FindNamed(name) is not { } placed ? isDeadHere
        : (isDeadHere || (placed.Thing is not null && _gone.Contains(name)) || WasDead(placed)) && (placed.Thing?.Respawns != true || _lost.Contains(name));

    private bool IsGone(Placed placed) => placed.Thing is not null && (_gone.Contains(placed.Name) || _freed.Contains(placed.Name));

    /// <summary>Finds what was asked for and has not landed yet.</summary>
    public bool TryFindAsked(WorldView view, DefinitionId name, out EntityId thing)
    {
        Placed? placed = FindNamed(name);
        bool isAsked = placed is not null && IsAsked(view, placed);
        thing = isAsked ? placed!.Is : default;
        return isAsked;
    }

    private static bool IsAsked(WorldView view, Placed placed) => !placed.IsLeaving && placed.AskedAt >= view.Tick - 1 && !view.Exists(placed.Is);

    /// <summary>Makes something for a rule that names it, asleep and after what is placed in it.</summary>
    public bool TryMakeNow(RuleContext rule, DefinitionId name, HashSet<EntityId> asleep, out EntityId thing)
    {
        if (TryFindAsked(rule.World, name, out thing))
        {
            return true;
        }
        if (!WillBeMade(rule.World, name))
        {
            return false;
        }
        Placed placed = FindNamed(name)!;
        if (placed.IsVolume)
        {
            if (!HasSpace(placed))
            {
                return false;
            }
            foreach (Placed inside in FindPlacedIn(SpaceOf(placed)))
            {
                if (!(inside.Name != default && rule.World.TryFind(inside.Name, out _)) && !IsAsked(rule.World, inside) && WillBeMade(rule.World, inside))
                {
                    TryMakeNow(rule, inside, asleep, out _);
                }
            }
        }
        return TryMakeNow(rule, placed, asleep, out thing);
    }

    private bool TryMakeNow(RuleContext rule, Placed placed, HashSet<EntityId> asleep, out EntityId thing)
    {
        try
        {
            thing = rule.Create(MakeOne(rule.World, placed), Lasts.ByItself);
        }
        catch (Exception error)
        {
            thing = default;
            NoteFailed(placed, error);
            return false;
        }
        NoteAsked(placed, thing, rule.World.Tick);
        rule.Leave(thing, staysInVolumes: true);
        asleep.Add(thing);
        return true;
    }

    private void NoteAsked(Placed placed, EntityId asked, long tick)
    {
        (placed.Is, placed.AskedAt, placed.IsLeaving) = (asked, tick, false);
        if (placed.Thing is null)
        {
            _askedLeft.Add(placed);
        }
    }

    // What is kept of it stays, so that a save has it and the next visit tries again.
    private void NoteFailed(Placed placed, Exception error)
    {
        placed.HasFailed = true;
        _report(placed.Name != default ? $"Making '{placed.Name}'" : $"Making what was left at {placed.At}", default, error);
    }

    private bool HasSpace(Placed volume)
    {
        try
        {
            SpaceOf(volume);
            return true;
        }
        catch (Exception error)
        {
            NoteFailed(volume, error);
            return false;
        }
    }

    /// <summary>From now on what is placed in a region is made, a few things in each step.</summary>
    public void BeginToMake(WorldView view, int region)
    {
        _beingMade.Add(region);
        foreach (Placed placed in _byRegion.GetValueOrDefault(region) ?? Nothing)
        {
            (placed.Is, placed.AskedAt, placed.HasFailed) = (view.Exists(placed.Is) ? placed.Is : default, -1, false);
        }
    }

    /// <summary>What is not made yet of a region is not made.</summary>
    public void StopMaking(int region)
    {
        ToAsk.Remove(region);
        _beingMade.Remove(region);
    }

    /// <summary>Whether something of a region is still to be made.</summary>
    public bool IsBeingMade(int region) => _beingMade.Contains(region);

    /// <summary>Whether something that the regions make waits where it stands until all of that region is there.</summary>
    public bool Waits(WorldView view, EntityId thing, Vector3 at) =>
        _beingMade.Count > 0 && (IsPlaced(view, thing) || _lasts(view, thing)) && IsOnLoadedGround(view, thing, at, _beingMade, out _);

    /// <summary>Whether nothing is still to be made near a place on ground that is loaded, also of what was removed since its region came.</summary>
    public bool IsAllThere(World world, Vector3 at, in ReachShape reach, HashSet<int> loadedRegions)
    {
        foreach (int region in loadedRegions)
        {
            foreach (Placed placed in _byRegion.GetValueOrDefault(region) ?? Nothing)
            {
                if (reach.Holds(at, placed.At) && FindPresence(world, placed) is Presence.Missing or Presence.Asked)
                {
                    return false;
                }
            }
        }
        return true;
    }

    /// <summary>Notes what is missing in a cell near a source, on ground that is loaded.</summary>
    public void LookNear(World world, (int X, int Z) cell, Vector3 feet, in ReachShape reach, HashSet<int> loadedRegions)
    {
        if (!_cells.TryGetValue(cell, out List<Placed>? there))
        {
            return;
        }
        foreach (Placed placed in there)
        {
            if (reach.Holds(feet, placed.At) && loadedRegions.Contains(placed.Region))
            {
                Look(world, placed, loadedRegions);
            }
        }
    }

    /// <summary>Takes the regions of which everything is there off those that are being made, before anybody wakes.</summary>
    public void FindReady(World world, HashSet<int> loadedRegions)
    {
        foreach (int region in _beingMade)
        {
            if (loadedRegions.Contains(region) && !ToAsk.Contains(region) && IsAllThere(world, region))
            {
                _done.Add(region);
            }
        }
        foreach (int region in _done)
        {
            _beingMade.Remove(region);
        }
        _done.Clear();
    }

    private bool IsAllThere(World world, int region)
    {
        foreach (Placed placed in _byRegion.GetValueOrDefault(region) ?? Nothing)
        {
            if (FindPresence(world, placed) is Presence.Missing or Presence.Asked)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Makes the nearest of what is missing, asleep but for volumes near a source.</summary>
    /// <param name="world">The world.</param>
    /// <param name="feet">Where the sources are.</param>
    /// <param name="reach">How near a source something is awake.</param>
    /// <param name="loadedRegions">The regions whose ground is there.</param>
    /// <param name="most">How many are made at most, with what they hold.</param>
    /// <param name="asleep">Gets those that are made asleep.</param>
    public void Make(World world, List<Vector3> feet, in ReachShape reach, HashSet<int> loadedRegions, int most, HashSet<EntityId> asleep)
    {
        foreach (int region in _beingMade)
        {
            foreach (Placed placed in loadedRegions.Contains(region) ? _byRegion.GetValueOrDefault(region) ?? Nothing : Nothing)
            {
                Look(world, placed, loadedRegions);
            }
        }
        for (int index = 0; index < _missing.Count; index++)
        {
            float nearest = float.PositiveInfinity;
            foreach (Vector3 at in feet)
            {
                nearest = Math.Min(nearest, Vector3.DistanceSquared(at, _missing[index].Thing.At));
            }
            _missing[index] = (_missing[index].Thing, nearest);
        }
        _missing.Sort(static (one, other) =>
        {
            int order = one.Distance.CompareTo(other.Distance);
            return order != 0 ? order : one.Thing.Index.CompareTo(other.Thing.Index);
        });
        int count = 0;
        for (int index = 0; index < _missing.Count && count < most; index++)
        {
            Placed placed = _missing[index].Thing;
            count += 1 + placed.HeldCount;
            try
            {
                NoteAsked(placed, world.Create(MakeOne(world.View, placed)), world.Tick);
            }
            catch (Exception error)
            {
                NoteFailed(placed, error);
                continue;
            }
            // Whoever is awake can be in a volume only while it is awake, and all who are placed in it are there.
            if (!placed.IsVolume || !reach.HoldsFromAny(feet, placed.At))
            {
                world.Leave(placed.Is, staysInVolumes: true);
                asleep.Add(placed.Is);
            }
        }
    }

    // Several sources may be near it. A volume comes after what is placed in it, or it would seem empty.
    private void Look(World world, Placed placed, HashSet<int> loadedRegions)
    {
        if (placed.LookedAt == world.Tick)
        {
            return;
        }
        placed.LookedAt = world.Tick;
        if (FindPresence(world, placed) != Presence.Missing || (placed.IsVolume && !HasSpace(placed)))
        {
            return;
        }
        if (placed.IsVolume)
        {
            _missingVolumes.Add(placed);
        }
        if (!placed.IsVolume || HasAllInside(world, placed, loadedRegions))
        {
            _missing.Add((placed, 0));
        }
    }

    private bool HasAllInside(World world, Placed volume, HashSet<int> loadedRegions)
    {
        bool hasAll = true;
        foreach (Placed placed in FindPlacedIn(SpaceOf(volume)))
        {
            if (loadedRegions.Contains(placed.Region) && FindPresence(world, placed) is Presence.Missing or Presence.Asked)
            {
                hasAll = false;
                Look(world, placed, loadedRegions);
            }
        }
        return hasAll;
    }

    /// <summary>Whether a place is in a volume that is still to be made, or was asked for in this step. Without who stands there the volume would seem
    /// empty.</summary>
    public bool IsInMissingVolume(Vector3 at)
    {
        foreach (Placed volume in _missingVolumes)
        {
            Volume space = SpaceOf(volume);
            if (space.Shape.Contains(space.Position, at))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Begins to look anew for what is missing.</summary>
    public void ForgetMissing()
    {
        _missing.Clear();
        _missingVolumes.Clear();
    }

    private Volume SpaceOf(Placed volume) =>
        volume.Space ??= (volume.Thing is { } thing ? _levels.Make(thing) : MakeLeft(volume, secondsSince: 0)).Volume!.Value;

    /// <summary>Whether somebody whose place is in a volume was removed or not made yet, and will be made.</summary>
    public bool AreAnyToReturn(WorldView view, in Volume space)
    {
        foreach (Placed placed in FindPlacedIn(space))
        {
            // The dead come back as well, and count for nobody.
            if (placed.HasBody && !(placed.Name != default && view.TryFind(placed.Name, out _)) && WillBeMade(view, placed) && !WasDead(placed))
            {
                return true;
            }
        }
        return false;
    }

    private bool WasDead(Placed placed) =>
        placed.Thing is null ? placed.WasDead : IsDead(FindKept(placed.Name));

    private bool IsDead(EntityRecord? kept) => kept is not null && _map.States.Life?.IsDead(kept) == true;

    // What is no volume itself and stands in one, until this is asked again.
    private List<Placed> FindPlacedIn(in Volume space)
    {
        _placedIn.Clear();
        Vector3 half = new(space.Shape.Size.Length() / 2);
        (int X, int Z) first = _cellOf(space.Position - half);
        (int X, int Z) last = _cellOf(space.Position + half);
        for (int x = first.X; x <= last.X; x++)
        {
            for (int z = first.Z; z <= last.Z; z++)
            {
                foreach (Placed placed in _cells.GetValueOrDefault((x, z)) ?? Nothing)
                {
                    if (!placed.IsVolume && space.Shape.Contains(space.Position, placed.At))
                    {
                        _placedIn.Add(placed);
                    }
                }
            }
        }
        return _placedIn;
    }

    private NewEntity MakeOne(WorldView view, Placed placed)
    {
        if (placed.Thing is not { } thing)
        {
            return MakeLeft(placed, SecondsSince(view, placed.Left.TakenAt));
        }
        return _changed.TryGet(thing.Id, out SavedChange change) ? MakeAgain(view, thing, change) : MakeAsNew(view, thing);
    }

    /// <summary>Something with this name was used up, taken from its place or removed, and not by the regions.</summary>
    /// <returns>Whether that is new.</returns>
    public bool NoteGone(DefinitionId name)
    {
        bool wasLeft = DropLeft(name);
        bool isNew = name != default && _byName.ContainsKey(name) && _gone.Add(name);
        if (isNew)
        {
            DropChange(name);
        }
        return isNew || wasLeft;
    }

    /// <summary>Lets what respawns be made again, once nobody is near where it is placed.</summary>
    /// <param name="feet">Where those are who keep the world awake.</param>
    /// <param name="reach">How far they do.</param>
    /// <param name="toDraw">Gets those that come again only with a chance, for <see cref="EndDraw"/>.</param>
    public void LetRespawn(List<Vector3> feet, in ReachShape reach, List<PlacedThing> toDraw)
    {
        if (feet.Count == 0)
        {
            return;
        }
        foreach (PlacedThing thing in _respawning)
        {
            if (!MayRespawn(thing.Id) || reach.HoldsFromAny(feet, thing.At))
            {
                continue;
            }
            if (thing.RespawnChance < 1)
            {
                toDraw.Add(thing);
            }
            else
            {
                Respawn(thing);
            }
        }
    }

    private bool MayRespawn(DefinitionId name) => _gone.Contains(name) && !_lost.Contains(name) && !_freed.Contains(name) && !_leftByName.ContainsKey(name);

    private void Respawn(PlacedThing thing)
    {
        RemoveFromGone(thing.Id);
        LetGo(thing.Id, _byName[thing.Id].Is);
        Put(_byName[thing.Id], thing.At);
    }

    /// <summary>It was drawn whether something comes again. If not, it is gone for good.</summary>
    public void EndDraw(DefinitionId name, bool respawns)
    {
        if (!MayRespawn(name))
        {
            return;
        }
        if (respawns)
        {
            Respawn(_byName[name].Thing!);
        }
        else
        {
            _lost.Add(name);
        }
    }

    // Of the piece that its content names, or where it stands: of its level, if a piece of that holds the place, and otherwise as for somebody who was nowhere.
    private int FindRegionOf(PlacedThing placed)
    {
        if (placed.Piece is { } piece)
        {
            return _map.RegionOf(_map.FindPiece(piece.Id));
        }
        int region = _map.FindRegionAt(placed.At, _map.FindRegion(_levels.LevelOf(placed)), _pieces, out bool isInOne);
        return isInOne ? region : -1;
    }

    private Presence FindPresence(World world, Placed placed)
    {
        WorldView view = world.View;
        // A pile that others have joined is no longer the one that was placed.
        if (view.Exists(placed.Is) && (placed.Name == default || view.TryGetName(placed.Is, out _)))
        {
            return Presence.There;
        }
        if (placed.Name != default && view.TryFind(placed.Name, out EntityId known))
        {
            if (placed.Thing is null)
            {
                NoteNameTaken(placed);
                return Presence.Gone;
            }
            placed.Is = known;
            return Presence.There;
        }
        return placed.HasFailed || IsGone(placed) ? Presence.Gone
            : placed.AskedAt < 0 ? Presence.Missing
            : placed.AskedAt == world.Tick ? Presence.Asked
            : Presence.Gone;
    }

    private NewEntity MakeAsNew(WorldView view, PlacedThing thing)
    {
        NewEntity made = _levels.Make(thing);
        return _making is null ? made : _making(view, thing, made);
    }
}
