// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using DotRecast.Core;
using DotRecast.Recast;

namespace Ore.Navigation.DotRecast;

/// <summary>What gives a mark to the ground in it.</summary>
/// <param name="Corners">Those of a convex shape, as seen from above, each as X, Y and Z.</param>
/// <param name="Lowest">The height where it begins.</param>
/// <param name="Highest">The height where it ends.</param>
internal readonly record struct MarkedVolume(float[] Corners, float Lowest, float Highest);

/// <summary>Marks the cells of a tile with what lies on them, while it is built, and numbers the different grounds that this gives.</summary>
internal sealed class TileMarking
{
    // Recast keeps an area in an int, and those of a tile are far below it.
    private const int Touched = 1 << 30;

    private readonly RcContext _context;
    private readonly RcCompactHeightfield _cells;

    // From 1. Each has the kind of the ground, and the marks in ascending order.
    private readonly List<(int Kind, int[] Marks)> _areas = [default];

    /// <param name="context">Of the build.</param>
    /// <param name="cells">The cells, whose areas are the kinds of the ground, from 1, or 0 where nobody walks.</param>
    public TileMarking(RcContext context, RcCompactHeightfield cells)
    {
        (_context, _cells) = (context, cells);
        Renumber(static _ => true, (_, area) => (area - 1, []));
    }

    /// <summary>Gives a mark to all cells that one of some volumes covers. Marks come in ascending order.</summary>
    public void Mark(int mark, IEnumerable<MarkedVolume> volumes)
    {
        Touch(volumes);
        MarkTouched(mark);
    }

    /// <summary>Gives a mark to the cells that are true.</summary>
    public void Mark(int mark, bool[] cells)
    {
        for (int cell = 0; cell < _cells.spanCount; cell++)
        {
            _cells.areas[cell] |= cells[cell] && _cells.areas[cell] != 0 ? Touched : 0;
        }
        MarkTouched(mark);
    }

    /// <summary>For each cell whether one of some volumes covers it.</summary>
    public bool[] Find(IEnumerable<MarkedVolume> volumes)
    {
        Touch(volumes);
        bool[] found = new bool[_cells.spanCount];
        for (int cell = 0; cell < found.Length; cell++)
        {
            found[cell] = (_cells.areas[cell] & Touched) != 0;
            _cells.areas[cell] &= ~Touched;
        }
        return found;
    }

    /// <summary>For each cell whether it lies in neither of two grounds and between both, as in a gap of less than a cell.</summary>
    public bool[] FindBetween(bool[] one, bool[] other)
    {
        bool[] found = new bool[_cells.spanCount];
        for (int column = 0; column < _cells.width * _cells.height; column++)
        {
            RcCompactCell here = _cells.cells[column];
            for (int cell = here.index; cell < here.index + here.count; cell++)
            {
                for (int side = 0; side < 4 && !found[cell] && !one[cell] && !other[cell]; side++)
                {
                    // The side across comes two further.
                    found[cell] = FindBeside(column, cell, side) is >= 0 and int before && FindBeside(column, cell, (side + 2) % 4) is >= 0 and int after
                        && one[before] && other[after];
                }
            }
        }
        return found;
    }

    private int FindBeside(int column, int cell, int side) =>
        RcRecast.GetCon(in _cells.spans[cell], side) is var step && step == RcRecast.RC_NOT_CONNECTED ? -1
            : _cells.cells[column + RcRecast.GetDirOffsetX(side) + (RcRecast.GetDirOffsetY(side) * _cells.width)].index + step;

    /// <summary>Numbers the grounds that are left by their kind and their marks, so that each build of the tile gives the same numbers.</summary>
    /// <exception cref="ArgumentException">There are more than a tile can have.</exception>
    public TileAreas Finish()
    {
        int[] used = [.. _cells.areas.Take(_cells.spanCount).Where(static area => area != 0).Distinct()];
        if (used.Length > TileAreas.Most)
        {
            throw new ArgumentException($"A tile has {used.Length} different grounds, by what lies on them. At most {TileAreas.Most} fit.");
        }
        Array.Sort(used, (one, other) => Compare(_areas[one], _areas[other]));
        int[] numberOf = new int[_areas.Count];
        for (int index = 0; index < used.Length; index++)
        {
            numberOf[used[index]] = index + 1;
        }
        for (int cell = 0; cell < _cells.spanCount; cell++)
        {
            _cells.areas[cell] = numberOf[_cells.areas[cell]];
        }
        int marks = 0;
        return new([.. used.Select(area => _areas[area].Kind)], [.. used.Select(area => marks += _areas[area].Marks.Length)], [.. used.SelectMany(area => _areas[area].Marks)]);
    }

    private void Touch(IEnumerable<MarkedVolume> volumes)
    {
        foreach (MarkedVolume volume in volumes)
        {
            RcAreas.MarkConvexPolyArea(_context, volume.Corners, volume.Lowest, volume.Highest, new RcAreaModification(Touched, Touched), _cells);
        }
    }

    private void MarkTouched(int mark) =>
        Renumber(static area => (area & Touched) != 0, (areas, area) => areas[area & ~Touched] is var before ? (before.Kind, [.. before.Marks, mark]) : default);

    private static int Compare((int Kind, int[] Marks) one, (int Kind, int[] Marks) other) =>
        one.Kind != other.Kind ? one.Kind.CompareTo(other.Kind) : one.Marks.AsSpan().SequenceCompareTo(other.Marks);

    // Cells that had the same number still have.
    private void Renumber(Func<int, bool> isMeant, Func<List<(int Kind, int[] Marks)>, int, (int Kind, int[] Marks)> make)
    {
        Dictionary<int, int> numberOf = [];
        for (int cell = 0; cell < _cells.spanCount; cell++)
        {
            int area = _cells.areas[cell];
            if (area == 0 || !isMeant(area))
            {
                continue;
            }
            ref int number = ref CollectionsMarshal.GetValueRefOrAddDefault(numberOf, area, out bool isKnown);
            if (!isKnown)
            {
                number = _areas.Count;
                _areas.Add(make(_areas, area));
            }
            _cells.areas[cell] = number;
        }
    }
}
