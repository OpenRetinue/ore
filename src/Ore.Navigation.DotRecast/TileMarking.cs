// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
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

    // In square metres. A triangle below it stands upright.
    private const float LeastArea = 1e-6f;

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

    /// <summary>For each cell whether its ground is that of one of some triangles or lies a little above it, by the height of the triangle at the middle of the cell.</summary>
    /// <param name="corners">Those of the triangles, three of each.</param>
    /// <param name="sideMeters">A triangle counts for the cells whose middle is in it, or no farther from it than this along X and Z.</param>
    /// <param name="lowestMeters">Where the cells begin, from the triangle up.</param>
    /// <param name="highestMeters">Where they end.</param>
    public bool[] FindOn(ReadOnlySpan<Vector3> corners, float sideMeters, float lowestMeters, float highestMeters)
    {
        bool[] found = new bool[_cells.spanCount];
        Vector3 origin = new(_cells.bmin.X, _cells.bmin.Y, _cells.bmin.Z);
        for (; corners.Length > 0; corners = corners[3..])
        {
            (Vector3 a, Vector3 b, Vector3 c) = (corners[0] - origin, corners[1] - origin, corners[2] - origin);
            float area = Cross(b - a, c - a);
            if (MathF.Abs(area) < LeastArea)
            {
                continue;
            }
            if (area < 0)
            {
                (b, c, area) = (c, b, -area);
            }
            Vector3 low = Vector3.Min(a, Vector3.Min(b, c));
            Vector3 high = Vector3.Max(a, Vector3.Max(b, c));
            // One value for each side of the triangle, which is not negative within it.
            Vector3 alongX = new(a.Z - b.Z, b.Z - c.Z, c.Z - a.Z);
            Vector3 alongZ = new(b.X - a.X, c.X - b.X, a.X - c.X);
            Vector3 atOrigin = new Vector3(Cross(a, b), Cross(b, c), Cross(c, a)) + (sideMeters * (Vector3.Abs(alongX) + Vector3.Abs(alongZ)));
            float slopeX = (((b.Y - a.Y) * (c.Z - a.Z)) - ((c.Y - a.Y) * (b.Z - a.Z))) / area;
            float slopeZ = (((c.Y - a.Y) * (b.X - a.X)) - ((b.Y - a.Y) * (c.X - a.X))) / area;
            // The middles that lie between the two.
            int firstX = Math.Max(0, (int)MathF.Ceiling(((low.X - sideMeters) / _cells.cs) - 0.5f));
            int lastX = Math.Min(_cells.width - 1, (int)MathF.Floor(((high.X + sideMeters) / _cells.cs) - 0.5f));
            int firstZ = Math.Max(0, (int)MathF.Ceiling(((low.Z - sideMeters) / _cells.cs) - 0.5f));
            int lastZ = Math.Min(_cells.height - 1, (int)MathF.Floor(((high.Z + sideMeters) / _cells.cs) - 0.5f));
            for (int z = firstZ; z <= lastZ; z++)
            {
                float middleZ = (z + 0.5f) * _cells.cs;
                for (int x = firstX; x <= lastX; x++)
                {
                    float middleX = (x + 0.5f) * _cells.cs;
                    if (!Vector3.GreaterThanOrEqualAll(atOrigin + (alongX * middleX) + (alongZ * middleZ), Vector3.Zero))
                    {
                        continue;
                    }
                    float height = Math.Clamp(a.Y + (slopeX * (middleX - a.X)) + (slopeZ * (middleZ - a.Z)), low.Y, high.Y);
                    int lowest = (int)MathF.Floor((height + lowestMeters) / _cells.ch);
                    int highest = (int)MathF.Floor((height + highestMeters) / _cells.ch);
                    RcCompactCell here = _cells.cells[x + (z * _cells.width)];
                    for (int cell = here.index; cell < here.index + here.count; cell++)
                    {
                        found[cell] |= _cells.areas[cell] != 0 && _cells.spans[cell].y >= lowest && _cells.spans[cell].y <= highest;
                    }
                }
            }
        }
        return found;

        static float Cross(Vector3 one, Vector3 other) => (one.X * other.Z) - (one.Z * other.X);
    }

    /// <summary>For each cell whether it lies in neither of two grounds and between both, as in a gap of less than a cell.</summary>
    /// <returns>Null if there is none.</returns>
    public bool[]? FindBetween(bool[] one, bool[] other)
    {
        bool[]? found = null;
        for (int column = 0; column < _cells.width * _cells.height; column++)
        {
            RcCompactCell here = _cells.cells[column];
            for (int cell = here.index; cell < here.index + here.count; cell++)
            {
                for (int side = 0; side < 4 && one[cell]; side++)
                {
                    int beside = FindBeside(column, cell, side);
                    if (beside < 0 || _cells.areas[beside] == 0 || one[beside] || other[beside])
                    {
                        continue;
                    }
                    int columnBeside = column + RcRecast.GetDirOffsetX(side) + (RcRecast.GetDirOffsetY(side) * _cells.width);
                    if (FindBeside(columnBeside, beside, side) is >= 0 and int across && other[across])
                    {
                        found ??= new bool[_cells.spanCount];
                        found[beside] = true;
                    }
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
