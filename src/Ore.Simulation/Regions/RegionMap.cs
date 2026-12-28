// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using Ore.Content;
using Ore.Physics;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;

namespace Ore.Simulation.Regions;

/// <summary>The pieces of a game and the regions they lie in, joined as the content says, from
/// <see cref="RegionRules.AddPieces"/>. Pieces and regions are numbered from 0 in the order of their ids.</summary>
public sealed class RegionMap
{
    private readonly DefinitionCatalog<Piece> _catalog;
    private readonly string _folder;
    private Joined? _pieces;
    private Joined? _regions;
    private Piece[] _all = [];
    private int[] _regionOf = [];
    private string[] _regionNames = [];
    private Dictionary<DefinitionId, int> _pieceNumbers = [];
    private Dictionary<string, int> _regionNumbers = [];
    private (int One, int Other)[] _apart = [];
    private (IReadOnlyList<StopPlace> Stops, int[][] RegionsAt)[] _platforms = [];
    private Dictionary<DefinitionId, (Vector3 Middle, int Region)[]> _namedStops = [];

    internal RegionMap(DefinitionCatalog<Piece> catalog, string folder, RegionStates states) =>
        (_catalog, _folder, States) = (catalog, folder, states);

    internal RegionStates States { get; }

    /// <summary>Frees somebody from their level, such as whoever joins the party.</summary>
    public Operation<FreeFromLevels, FreedFromLevels> FreeFromLevels => States.FreeFromLevels;

    /// <summary>The spawners of the game, once it is built, or null if it has none.</summary>
    internal Func<Spawners?> GetSpawners { get; init; } = static () => null;

    /// <summary>The stops of each platform of the levels, once the game is built, from <see cref="Things.LevelRules.AddLevels"/>.</summary>
    internal Func<IEnumerable<IReadOnlyList<StopPlace>>> GetStops { get; set; } = static () => [];

    /// <summary>The pieces, joined by their links.</summary>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public IJoinedAreas Pieces => Ensure()._pieces!;

    /// <summary>The regions, joined where a link joins pieces of two of them, and by the platforms that go from one to another. Such a platform joins them at the
    /// stop in the region that one comes from, so the way back has another point.</summary>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public IJoinedAreas Regions => Ensure()._regions!;

    /// <summary>Each two regions that are never there at once, by <see cref="Piece.Apart"/>, such as for the build of their ground.</summary>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public IReadOnlyList<(string One, string Other)> RegionsApart => [.. Ensure()._apart.Select(pair => (_regionNames[pair.One], _regionNames[pair.Other]))];

    internal IReadOnlyList<(int One, int Other)> NumbersApart => Ensure()._apart;

    internal bool AreApart(int one, int other)
    {
        foreach ((int first, int second) in Ensure()._apart)
        {
            if ((first == one && second == other) || (first == other && second == one))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>What is wrong with the regions that a piece names as apart.</summary>
    internal IEnumerable<ContentProblem> FindFaultsApart(FoundValue<Piece> found)
    {
        int own = RegionOf(FindPiece(found.Value.Id));
        foreach ((int index, string name) in (found.Value.Apart ?? []).Index())
        {
            int other = FindRegion(name);
            string? fault = other < 0 ? $"No piece lies in a region '{name}'."
                : other == own ? "A region cannot be apart from itself."
                : FindWhatJoins(own, other);
            if (fault is not null)
            {
                yield return found.Problem(fault, $".apart[{index}]");
            }
        }
    }

    private string? FindWhatJoins(int own, int other)
    {
        string both = $"joins '{_regionNames[own]}' and '{_regionNames[other]}', so both have to be there at once.";
        for (int piece = 0; piece < _all.Length; piece++)
        {
            foreach (PieceLink link in _all[piece].Links ?? [])
            {
                int to = _regionOf[_pieceNumbers[link.To.Id]];
                if ((_regionOf[piece] == own && to == other) || (_regionOf[piece] == other && to == own))
                {
                    return $"The link from '{_all[piece].Id}' to '{link.To.Id}' {both}";
                }
            }
        }
        foreach ((IReadOnlyList<StopPlace> stops, int[][] regionsAt) in _platforms)
        {
            if (regionsAt.Any(regions => regions.Contains(own)) && regionsAt.Any(regions => regions.Contains(other)))
            {
                int several = Array.FindIndex(regionsAt, regions => regions.Length > 1 && (regions.Contains(own) || regions.Contains(other)));
                return $"The platform '{stops[0].Platform}' {both}" + (several < 0 ? ""
                    : $" Its stop '{stops[several].Position}' names no 'piece', so it counts in '{string.Join("', '", regionsAt[several].Select(region => _regionNames[region]))}'.");
            }
        }
        return null;
    }

    /// <summary>Whether a stop of a platform names its piece.</summary>
    internal bool HasNamedStops => Ensure()._namedStops.Count > 0;

    /// <summary>The region of the piece that a platform names for a stop, or -1 if it names none.</summary>
    /// <param name="platform">The platform.</param>
    /// <param name="middle">The middle of its volume at the stop.</param>
    [NoAllocation]
    internal int FindRegionOfStop(DefinitionId platform, Vector3 middle)
    {
        if (Ensure()._namedStops.TryGetValue(platform, out (Vector3 Middle, int Region)[]? stops))
        {
            foreach ((Vector3 at, int region) in stops)
            {
                if (at == middle)
                {
                    return region;
                }
            }
        }
        return -1;
    }

    /// <summary>The piece with a number, as <see cref="Pieces"/> counts them.</summary>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    public Piece GetPiece(int piece) => Ensure()._all[piece];

    /// <summary>The number of a piece, or -1 if there is none with this id.</summary>
    public int FindPiece(DefinitionId id) => Ensure()._pieceNumbers.GetValueOrDefault(id, -1);

    internal string RegionNameOf(DefinitionId piece) => GetRegionName(RegionOf(FindPiece(piece)));

    /// <summary>The region that a piece lies in.</summary>
    public int RegionOf(int piece) => Ensure()._regionOf[piece];

    /// <summary>The name of the region with a number, as <see cref="Regions"/> counts them.</summary>
    /// <exception cref="InvalidOperationException">The game is not built yet.</exception>
    [NoAllocation]
    public string GetRegionName(int region) => Ensure()._regionNames[region];

    /// <summary>The number of a region, or -1 if no piece lies in one of this name.</summary>
    public int FindRegion(string name) => Ensure()._regionNumbers.GetValueOrDefault(name, -1);

    /// <summary>
    /// The piece that somebody whose feet are at <paramref name="feet"/> stands in, or -1 if there is none. Where boxes overlap, such as
    /// floors above each other, it is the one whose floor is closest below the feet.
    /// </summary>
    public int FindPieceAt(Vector3 feet)
    {
        Ensure();
        int found = -1;
        for (int piece = 0; piece < _all.Length; piece++)
        {
            found = Better(piece, found, feet);
        }
        return found;
    }

    // Pieces do not move, so an index of them is made once for a world, and asked instead of looking at every piece.
    internal void AddPieces(ISpatialIndex index)
    {
        Ensure();
        for (int piece = 0; piece < _all.Length; piece++)
        {
            index.Add((ulong)piece, new BoundingBox(_all[piece].Min, _all[piece].Max), 0);
        }
    }

    internal void RemovePieces(ISpatialIndex index)
    {
        for (int piece = 0; piece < _all.Length; piece++)
        {
            index.Remove((ulong)piece);
        }
    }

    // As FindPieceAt, with the pieces that AddPieces put in the index.
    internal int FindPieceAt(Vector3 feet, ISpatialIndex pieces)
    {
        Ensure();
        PieceAt found = new(this, feet);
        pieces.FindOverlaps(new BoundingBox(feet - Near, feet + Near), 1u, ref found);
        return found.Piece;
    }

    /// <summary>
    /// The region of somebody whose feet are here and who was in the region <paramref name="before"/>, or in none for -1. Where pieces of several regions hold
    /// the feet, such as on a bridge over a road, it is the one they were in, then one that is joined to it, and then that of the highest floor. In no piece,
    /// such as in the air, they stay in the region they were in.
    /// </summary>
    internal int FindRegionAt(Vector3 feet, int before, ISpatialIndex pieces, out bool isInOne)
    {
        Ensure();
        RegionAt found = new(this, feet, before);
        pieces.FindOverlaps(new BoundingBox(feet - Near, feet + Near), 1u, ref found);
        isInOne = found.Piece >= 0;
        return isInOne ? _regionOf[found.Piece] : before;
    }

    /// <summary>Whether a piece of one of these regions holds the feet.</summary>
    internal bool IsInOneOf(HashSet<int> regions, Vector3 feet, ISpatialIndex pieces, out bool isInPiece)
    {
        Ensure();
        AnyAt found = new(this, feet, regions);
        pieces.FindOverlaps(new BoundingBox(feet - Near, feet + Near), 1u, ref found);
        isInPiece = found.IsInPiece;
        return found.IsInOne;
    }

    private struct AnyAt(RegionMap map, Vector3 feet, HashSet<int> regions) : ISpatialIndexFound
    {
        public bool IsInPiece { get; private set; }

        public bool IsInOne { get; private set; }

        public void Found(ulong key, in BoundingBox bounds)
        {
            if (!IsInOne && map.Better((int)key, -1, feet) >= 0)
            {
                IsInPiece = true;
                IsInOne = regions.Contains(map._regionOf[(int)key]);
            }
        }
    }

    private int RankOf(int region, int before)
    {
        if (region == before)
        {
            return 2;
        }
        for (int index = 0; before >= 0 && index < _regions!.GetLinkCount(before); index++)
        {
            if (_regions.GetLink(before, index).Neighbour == region)
            {
                return 1;
            }
        }
        return 0;
    }

    private struct RegionAt(RegionMap map, Vector3 feet, int before) : ISpatialIndexFound
    {
        private int _rank = -1;

        public int Piece { get; private set; } = -1;

        public void Found(ulong key, in BoundingBox bounds)
        {
            int piece = (int)key;
            if (map.Better(piece, -1, feet) < 0)
            {
                return;
            }
            int rank = map.RankOf(map._regionOf[piece], before);
            if (rank > _rank || (rank == _rank && map.Better(piece, Piece, feet) == piece))
            {
                (_rank, Piece) = (rank, piece);
            }
        }
    }

    // The piece if it holds the feet and its floor is higher than that of the one found so far, or as high and it comes first.
    private int Better(int piece, int found, Vector3 feet)
    {
        Piece box = _all[piece];
        bool holds = feet.X >= box.Min.X && feet.X <= box.Max.X && feet.Z >= box.Min.Z && feet.Z <= box.Max.Z
            && feet.Y >= box.Min.Y && feet.Y <= box.Max.Y;
        return holds && (found < 0 || box.Min.Y > _all[found].Min.Y || (box.Min.Y == _all[found].Min.Y && piece < found)) ? piece : found;
    }

    // So that the index misses no piece whose side the feet touch.
    private static readonly Vector3 Near = new(0.001f);

    private struct PieceAt(RegionMap map, Vector3 feet) : ISpatialIndexFound
    {
        public int Piece { get; private set; } = -1;

        public void Found(ulong key, in BoundingBox bounds) => Piece = map.Better((int)key, Piece, feet);
    }

    private RegionMap Ensure()
    {
        if (_pieces is not null)
        {
            return this;
        }
        _all = [.. _catalog.All.OrderBy(static piece => piece.Id.Value, StringComparer.Ordinal)];
        _pieceNumbers = _all.Select(static (piece, number) => (piece.Id, number)).ToDictionary();
        string[] regionOfPiece = [.. _all.Select(piece => ContentGroups.Of(_catalog.PathOf(piece.Id), _folder))];
        _regionNames = [.. regionOfPiece.Distinct().Order(StringComparer.Ordinal)];
        _regionNumbers = _regionNames.Select(static (name, number) => (name, number)).ToDictionary();
        _regionOf = [.. regionOfPiece.Select(name => _regionNumbers[name])];
        Joined pieces = new(_all.Length);
        Joined regions = new(_regionNames.Length);
        for (int piece = 0; piece < _all.Length; piece++)
        {
            foreach (PieceLink link in _all[piece].Links ?? [])
            {
                int other = _pieceNumbers[link.To.Id];
                pieces.Join(piece, other, link.At);
                if (_regionOf[piece] != _regionOf[other])
                {
                    regions.Join(_regionOf[piece], _regionOf[other], link.At);
                }
            }
        }
        _apart = [.. _all.SelectMany((piece, number) => (piece.Apart ?? []).Where(_regionNumbers.ContainsKey).Select(name => (One: _regionOf[number], Other: _regionNumbers[name])))
            .Where(static pair => pair.One != pair.Other).Select(static pair => pair.One < pair.Other ? pair : (One: pair.Other, Other: pair.One)).Distinct().Order()];
        (_pieces, _regions) = (pieces, regions);
        _platforms = [.. GetStops().Select(stops => (stops, FindRegionsAt(stops)))];
        foreach ((IReadOnlyList<StopPlace> stops, int[][] regionsAt) in _platforms)
        {
            JoinByPlatform(stops, regionsAt, regions);
        }
        _namedStops = _platforms.SelectMany(static platform => platform.Stops).Where(static stop => stop.Piece is not null)
            .GroupBy(static stop => stop.Platform, stop => (stop.Middle, _regionOf[_pieceNumbers[stop.Piece!.Value]]))
            .ToDictionary(static stops => stops.Key, static stops => stops.ToArray());
        return this;
    }

    // A place can lie in several regions, such as in a shaft that belongs to both floors, and somebody there can be in any of them.
    private int[][] FindRegionsAt(IReadOnlyList<StopPlace> stops) => [.. stops.Select(stop => stop.Piece is { } piece ? [_regionOf[_pieceNumbers[piece]]]
        : Enumerable.Range(0, _all.Length).Where(number => _all[number].Holds(stop.At)).Select(number => _regionOf[number]).Distinct().Order().ToArray())];

    private static void JoinByPlatform(IReadOnlyList<StopPlace> stops, int[][] regionsAt, Joined regions)
    {
        int[] all = [.. regionsAt.SelectMany(static found => found).Distinct().Order()];
        for (int stop = 0; stop < stops.Count; stop++)
        {
            foreach (int from in regionsAt[stop])
            {
                foreach (int to in all)
                {
                    if (to != from)
                    {
                        regions.JoinOneWay(from, to, stops[stop].At);
                    }
                }
            }
        }
    }

    /// <summary>Where a platform stops, with the middle of its volume there, and the piece if the level names one.</summary>
    internal readonly record struct StopPlace(DefinitionId Platform, string Position, Vector3 At, Vector3 Middle, DefinitionId? Piece);

    private sealed class Joined(int count) : IJoinedAreas
    {
        private readonly List<AreaLink>[] _links = [.. Enumerable.Range(0, count).Select(static _ => new List<AreaLink>())];

        public int Count => _links.Length;

        public int GetLinkCount(int area) => _links[area].Count;

        public AreaLink GetLink(int area, int index) => _links[area][index];

        public void Join(int one, int other, Vector3 at)
        {
            JoinOneWay(one, other, at);
            JoinOneWay(other, one, at);
        }

        public void JoinOneWay(int from, int to, Vector3 at) => _links[from].Add(new(to, at));
    }
}

/// <summary>The setup call for worlds that are loaded region by region.</summary>
public static class RegionRules
{
    /// <summary>Adds the pieces of the regions of a game, each in a file such as <c>pieces/castle.json</c> or a folder such as
    /// <c>pieces/castle</c>, with a list of <see cref="Piece"/>.</summary>
    /// <remarks>It also declares what a world of regions keeps in a save, from <see cref="WorldRegions"/>.</remarks>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static RegionMap AddPieces(this GameSetup setup, string folder = "pieces")
    {
        ArgumentNullException.ThrowIfNull(setup);
        DefinitionCatalog<Piece> pieces = setup.Content.AddDefinitions<Piece>(folder, check: FindFaults);
        setup.Rules.AddRule("regions:exit", 1, new ExitRule());
        setup.Rules.AddRule("regions:keeps-awake", 1, new KeepsAwakeRule());
        setup.AddLastStep(() =>
        {
            Dictionary<(Vector3 Min, Vector3 Max), DefinitionId> boxes = [];
            foreach (Piece piece in pieces.All.OrderBy(static piece => piece.Id.Value, StringComparer.Ordinal))
            {
                boxes.TryAdd((piece.Min, piece.Max), piece.Id);
            }
            return setup.Content.FindAll<Piece>().SelectMany(found => FindFaultsWithOthers(found, boxes));
        });
        RegionMap map = new(pieces, folder.TrimEnd('/'), new RegionStates(setup)) { GetSpawners = () => setup.Spawners };
        setup.AddLastStep(() => setup.Content.FindAll<Piece>().SelectMany(map.FindFaultsApart));
        setup.Regions = map;
        return map;

        static IEnumerable<ContentProblem> FindFaultsWithOthers(FoundValue<Piece> found, Dictionary<(Vector3 Min, Vector3 Max), DefinitionId> boxes)
        {
            Piece piece = found.Value;
            for (int index = 0; index < (piece.Links?.Count ?? 0); index++)
            {
                PieceLink link = piece.Links![index];
                if (!piece.Holds(link.At) && !link.To.Definition.Holds(link.At))
                {
                    yield return found.Problem($"The point lies in neither '{piece.Id}' nor '{link.To.Id}', so a source would not reach the other by it.", $".links[{index}].at");
                }
            }
            if (boxes[(piece.Min, piece.Max)] is var first && first != piece.Id)
            {
                yield return found.Problem($"It has the box of '{first}', so only one of them is ever the piece that holds a point.");
            }
        }

        static IEnumerable<DefinitionFault> FindFaults(Piece piece)
        {
            if (!(piece.Min.X <= piece.Max.X && piece.Min.Y <= piece.Max.Y && piece.Min.Z <= piece.Max.Z))
            {
                yield return new("$.max", "Each part of 'max' needs to be at least that of 'min'.");
            }
            if (!WorldSize.Holds(piece.Min))
            {
                yield return new("$.min", WorldSize.Fault);
            }
            if (!WorldSize.Holds(piece.Max))
            {
                yield return new("$.max", WorldSize.Fault);
            }
            if (piece.Floor is { } floor && string.IsNullOrWhiteSpace(floor))
            {
                yield return new("$.floor", "A floor needs a name. Leave it out for the floor without one.");
            }
            foreach ((PieceLink link, int index) in (piece.Links ?? []).Select(static (link, index) => (link, index)))
            {
                if (link.To.Id == piece.Id)
                {
                    yield return new($"$.links[{index}].to", "A piece cannot be joined to itself.");
                }
            }
        }
    }

    /// <summary>Adds the arrivals of a game, each in a file such as <c>arrivals/cellar.json</c> or a folder such as <c>arrivals/cellar</c>,
    /// with a list of <see cref="Arrival"/>. Each lies in a region of the pieces.</summary>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static Arrivals AddArrivals(this GameSetup setup, RegionMap pieces, string folder = "arrivals")
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(pieces);
        DefinitionCatalog<Arrival> catalog = setup.Content.AddDefinitions<Arrival>(folder, check: FindFaults);
        Arrivals arrivals = new(catalog, folder.TrimEnd('/'), setup.Facts);
        setup.AddLastStep(() => setup.Content.FindAll<Arrival>()
            .Where(one => pieces.FindRegion(arrivals.RegionOf(one.Value)) < 0)
            .Select(one => one.Problem($"No piece lies in the region '{arrivals.RegionOf(one.Value)}' of the arrival.")));
        return arrivals;

        IEnumerable<DefinitionFault> FindFaults(Arrival arrival)
        {
            if (!WorldSize.Holds(arrival.At))
            {
                yield return new("$.at", WorldSize.Fault);
            }
            if (arrival.OpensWith is { } opens && setup.Facts.RolesIn(opens).FirstOrDefault() is { } role)
            {
                yield return new("$.opensWith", $"It is read without somebody, so there is no '{role}'.");
            }
        }
    }
}
