// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using DotRecast.Detour;

namespace Ore.Navigation.DotRecast;

/// <summary>
/// Numbers the polygons so that two have the same number when a path joins them. It answers whether there is a way
/// without a search, which would visit everything that can be reached.
/// </summary>
/// <remarks>The polygons of a tile that hang together within it are a part. The parts of a tile are found again only when the tile has changed, and what is left for
/// each change is to join the parts of all tiles.</remarks>
internal sealed class GroundLabels
{
    private readonly Stack<int> _open = new();
    private Parts[] _parts = [];

    // For each part the first one that it is joined with. There is no part 0.
    private int[] _joined = [];

    /// <summary>The change of the ground that the numbers belong to.</summary>
    public long Version { get; set; } = -1;

    /// <summary>The number of a polygon, or 0 if the filter does not allow it. That includes one of a tile that was placed since, whose ground is not there yet.</summary>
    public int Of(DtMeshTile tile, DtPoly polygon)
    {
        ref Parts parts = ref _parts[tile.index];
        int part = parts.Salt == tile.salt ? parts.OfPolygons[polygon.index] : 0;
        return part == 0 ? 0 : _joined[parts.Before + part];
    }

    public void Update(Ground ground, GroundFilter filter)
    {
        if (_parts.Length != ground.Mesh.GetMaxTiles())
        {
            _parts = new Parts[ground.Mesh.GetMaxTiles()];
        }
        int count = 0;
        foreach (Ground.Tile tile in ground.Tiles)
        {
            if (tile.Reference == 0)
            {
                continue;
            }
            DtMeshTile placed = ground.Mesh.GetTileByRef(tile.Reference);
            ref Parts parts = ref _parts[placed.index];
            if (parts.Salt != placed.salt || parts.Closings != tile.Closings || parts.Layers != tile.Layers)
            {
                FindParts(placed, filter, ref parts);
                (parts.Salt, parts.Closings, parts.Layers) = (placed.salt, tile.Closings, tile.Layers);
            }
            parts.Before = count;
            count += parts.Count;
        }

        if (_joined.Length <= count)
        {
            _joined = new int[Math.Max(count + 1, 2 * _joined.Length)];
        }
        for (int part = 0; part <= count; part++)
        {
            _joined[part] = part;
        }
        foreach (Ground.Tile tile in ground.Tiles)
        {
            if (tile.Reference != 0)
            {
                Join(ground, tile);
            }
        }
        for (int part = 1; part <= count; part++)
        {
            // It is joined with one before it, which has its last number already.
            _joined[part] = _joined[_joined[part]];
        }
    }

    private void FindParts(DtMeshTile tile, GroundFilter filter, ref Parts parts)
    {
        int count = tile.data.header.polyCount;
        if (parts.OfPolygons is null || parts.OfPolygons.Length < count)
        {
            parts.OfPolygons = new int[count];
        }
        Array.Clear(parts.OfPolygons);
        parts.Count = 0;
        for (int first = 0; first < count; first++)
        {
            if (!TryAdd(tile, first, filter, parts.OfPolygons, parts.Count + 1))
            {
                continue;
            }
            parts.Count++;
            while (_open.TryPop(out int current))
            {
                for (int link = tile.data.polys[current].firstLink; link != DtDetour.DT_NULL_LINK; link = tile.links[link].next)
                {
                    long next = tile.links[link].refs;
                    if (next != 0 && DtDetour.DecodePolyIdTile(next) == tile.index)
                    {
                        TryAdd(tile, DtDetour.DecodePolyIdPoly(next), filter, parts.OfPolygons, parts.Count);
                    }
                }
            }
        }
    }

    private bool TryAdd(DtMeshTile tile, int polygon, GroundFilter filter, int[] parts, int part)
    {
        if (parts[polygon] != 0 || !filter.Allows(tile, tile.data.polys[polygon]))
        {
            return false;
        }
        parts[polygon] = part;
        _open.Push(polygon);
        return true;
    }

    private void Join(Ground ground, Ground.Tile tile)
    {
        ref Parts own = ref _parts[DtDetour.DecodePolyIdTile(tile.Reference)];
        foreach ((int polygon, int otherTile, int otherPolygon) in CollectionsMarshal.AsSpan(ground.BordersOf(tile)))
        {
            ref Parts others = ref _parts[otherTile];
            int part = own.OfPolygons[polygon];
            int other = others.OfPolygons[otherPolygon];
            if (part == 0 || other == 0)
            {
                continue;
            }
            part = FirstOf(own.Before + part);
            other = FirstOf(others.Before + other);
            _joined[Math.Max(part, other)] = Math.Min(part, other);
        }
    }

    private int FirstOf(int part)
    {
        while (_joined[part] != part)
        {
            part = _joined[part] = _joined[_joined[part]];
        }
        return part;
    }

    /// <summary>The parts of a tile, and what of the tile they were found for.</summary>
    private struct Parts
    {
        // Detour counts it up when it takes a tile away, and it is never 0.
        public int Salt;
        public int Closings;
        public uint[] Layers;

        /// <summary>The part of each polygon, from 1, or 0 for one that the filter does not allow.</summary>
        public int[] OfPolygons;
        public int Count;

        /// <summary>How many parts the tiles before it have.</summary>
        public int Before;
    }
}
