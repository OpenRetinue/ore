// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using Ore.Navigation;
using Ore.Simulation.Exploration;
using GVector2 = Godot.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Ore.Godot;

/// <summary>What is drawn of the ground of one floor, made on any thread. Points are the X and Z of the world.</summary>
internal sealed class FloorShape
{
    // A triangle or a line that lies on two floors is cut until its parts are this short, and then belongs to the floor of its middle.
    private const float LeastMeters = 0.5f;

    // The ground of a navigation mesh can lie a little below the floor of its piece.
    private static readonly Vector3 Lift = new(0, 0.5f, 0);

    // Corners are put on this grid, so that equal ones are equal to the bit.
    private const float GridPerMeter = 1024;
    private const float OnSideMeters = 0.0015f;
    private const float CellMeters = 2;

    private readonly List<GVector2> _triangles = [];
    private readonly List<(GVector2 Start, GVector2 End)> _borders = [];
    private readonly List<GVector2> _points = [];
    private readonly List<GVector2> _offsets = [];
    private readonly List<int> _indices = [];
    private readonly Dictionary<GVector2, int> _numbers = [];
    private readonly HashSet<(int X, int Z)> _squares = [];

    /// <summary>The corners of the triangles. Those of a border lie on its line.</summary>
    public GVector2[] Points { get; private set; } = [];

    /// <summary>Where a corner of a border is moved to, in halves of the border's width, or zero for one of the ground.</summary>
    public GVector2[] Offsets { get; private set; } = [];

    /// <summary>Three for each triangle, those of the borders last.</summary>
    public int[] Indices { get; private set; } = [];

    /// <summary>The squares of <see cref="ExploredRegions"/> that have ground.</summary>
    public IReadOnlyCollection<(int X, int Z)> Squares => _squares;

    /// <summary>Splits ground by the floors that its places are on, as <see cref="ExploredRegions.TryFindLayer"/> finds them, so that the ground and its squares agree. Ground where no piece is
    /// is left out.</summary>
    public static Dictionary<ExploredLayer, FloorShape> Split(GroundSurface surface, ExploredRegions explored, CancellationToken cancellationToken)
    {
        Dictionary<ExploredLayer, FloorShape> floors = [];
        for (int first = 0; first + 2 < surface.Triangles.Count; first += 3)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddTriangle(
                floors, explored, surface.Vertices[surface.Triangles[first]], surface.Vertices[surface.Triangles[first + 1]], surface.Vertices[surface.Triangles[first + 2]]);
        }
        for (int first = 0; first + 1 < surface.Borders.Count; first += 2)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddBorder(floors, explored, surface.Vertices[surface.Borders[first]], surface.Vertices[surface.Borders[first + 1]]);
        }
        Dictionary<(int X, int Z), HashSet<GVector2>> corners = [];
        foreach (FloorShape floor in floors.Values)
        {
            foreach (GVector2 corner in floor._triangles)
            {
                (int X, int Z) cell = CellOf(corner);
                if (!corners.TryGetValue(cell, out HashSet<GVector2>? inCell))
                {
                    corners.Add(cell, inCell = []);
                }
                inCell.Add(corner);
            }
        }
        foreach (FloorShape floor in floors.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            floor.Join(corners);
            foreach ((GVector2 start, GVector2 end) in floor._borders)
            {
                floor.AddLine(start, end);
            }
            (floor.Points, floor.Offsets, floor.Indices) = ([.. floor._points], [.. floor._offsets], [.. floor._indices]);
        }
        return floors;
    }

    private static void AddTriangle(Dictionary<ExploredLayer, FloorShape> floors, ExploredRegions explored, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 middle = (a + b + c) / 3;
        ExploredLayer? floor = FindFloor(explored, middle);
        (float ab, float bc, float ca) = (Vector3.DistanceSquared(a, b), Vector3.DistanceSquared(b, c), Vector3.DistanceSquared(c, a));
        float longest = MathF.Max(ab, MathF.Max(bc, ca));
        if (longest <= LeastMeters * LeastMeters || (IsOn(a) && IsOn(b) && IsOn(c) && IsOn((a + b) / 2) && IsOn((b + c) / 2) && IsOn((c + a) / 2)))
        {
            if (floor is { } on)
            {
                FloorOf(floors, on).Add(a, b, c, explored.SquareMeters);
            }
            return;
        }
        if (longest == bc)
        {
            (a, b, c) = (b, c, a);
        }
        else if (longest == ca)
        {
            (a, b, c) = (c, a, b);
        }
        Vector3 half = (a + b) / 2;
        AddTriangle(floors, explored, a, half, c);
        AddTriangle(floors, explored, half, b, c);

        // A corner can lie on the side of a piece, so ask a little inside.
        bool IsOn(Vector3 point) => FindFloor(explored, Vector3.Lerp(point, middle, 0.02f)) == floor;
    }

    private static void AddBorder(Dictionary<ExploredLayer, FloorShape> floors, ExploredRegions explored, Vector3 start, Vector3 end)
    {
        Vector3 middle = (start + end) / 2;
        ExploredLayer? floor = FindFloor(explored, middle);
        if (Vector3.DistanceSquared(start, end) > LeastMeters * LeastMeters
            && (FindFloor(explored, Vector3.Lerp(start, middle, 0.02f)) != floor || FindFloor(explored, Vector3.Lerp(end, middle, 0.02f)) != floor))
        {
            AddBorder(floors, explored, start, middle);
            AddBorder(floors, explored, middle, end);
        }
        else if (floor is { } on)
        {
            FloorOf(floors, on)._borders.Add((new(start.X, start.Z), new(end.X, end.Z)));
        }
    }

    private static ExploredLayer? FindFloor(ExploredRegions explored, Vector3 point) =>
        explored.TryFindLayer(point, out ExploredLayer layer) || explored.TryFindLayer(point + Lift, out layer) ? layer : null;

    private static FloorShape FloorOf(Dictionary<ExploredLayer, FloorShape> floors, ExploredLayer layer)
    {
        if (!floors.TryGetValue(layer, out FloorShape? floor))
        {
            floors.Add(layer, floor = new());
        }
        return floor;
    }

    private void Add(Vector3 a, Vector3 b, Vector3 c, float side)
    {
        (GVector2 one, GVector2 two, GVector2 three) = (OnGrid(a), OnGrid(b), OnGrid(c));
        if ((two - one).Cross(three - one) == 0)
        {
            return;
        }
        _triangles.AddRange([one, two, three]);
        GVector2 low = one.Min(two).Min(three), high = one.Max(two).Max(three);
        for (int z = (int)MathF.Floor(low.Y / side); z <= (int)MathF.Floor(high.Y / side); z++)
        {
            for (int x = (int)MathF.Floor(low.X / side); x <= (int)MathF.Floor(high.X / side); x++)
            {
                GVector2 square = new((x + 0.5f) * side, (z + 0.5f) * side);
                if (!IsApart(one, two, three, square, side) && !IsApart(two, three, one, square, side) && !IsApart(three, one, two, square, side))
                {
                    _squares.Add((x, z));
                }
            }
        }
    }

    // Where a corner of one triangle lies on the side of another, the graphics card can leave a gap of a pixel. The other gets that corner too.
    private void Join(Dictionary<(int X, int Z), HashSet<GVector2>> corners)
    {
        List<GVector2> outline = [];
        for (int first = 0; first < _triangles.Count; first += 3)
        {
            outline.Clear();
            for (int side = 0; side < 3; side++)
            {
                AddSide(_triangles[first + side], _triangles[first + ((side + 1) % 3)]);
            }
            if (outline.Count == 3)
            {
                _indices.AddRange([NumberOf(outline[0]), NumberOf(outline[1]), NumberOf(outline[2])]);
                continue;
            }
            int middle = NumberOf((_triangles[first] + _triangles[first + 1] + _triangles[first + 2]) / 3);
            for (int index = 0; index < outline.Count; index++)
            {
                _indices.AddRange([middle, NumberOf(outline[index]), NumberOf(outline[(index + 1) % outline.Count])]);
            }
        }

        void AddSide(GVector2 start, GVector2 end)
        {
            outline.Add(start);
            int before = outline.Count;
            GVector2 along = (end - start).Normalized();
            float length = start.DistanceTo(end);
            GVector2 margin = new(OnSideMeters, OnSideMeters);
            (int X, int Z) low = CellOf(start.Min(end) - margin), high = CellOf(start.Max(end) + margin);
            for (int z = low.Z; z <= high.Z; z++)
            {
                for (int x = low.X; x <= high.X; x++)
                {
                    foreach (GVector2 corner in corners.GetValueOrDefault((x, z)) ?? [])
                    {
                        GVector2 to = corner - start;
                        if (corner != start && corner != end && to.Dot(along) > 0 && to.Dot(along) < length && MathF.Abs(to.Cross(along)) < OnSideMeters)
                        {
                            outline.Add(corner);
                        }
                    }
                }
            }
            outline.Sort(before, outline.Count - before, Comparer<GVector2>.Create((one, two) => one.DistanceSquaredTo(start).CompareTo(two.DistanceSquaredTo(start))));
        }
    }

    private static GVector2 OnGrid(Vector3 point) => new(MathF.Round(point.X * GridPerMeter) / GridPerMeter, MathF.Round(point.Z * GridPerMeter) / GridPerMeter);

    private static (int X, int Z) CellOf(GVector2 point) => ((int)MathF.Floor(point.X / CellMeters), (int)MathF.Floor(point.Y / CellMeters));

    // Whether a square lies beyond a side of a triangle.
    private static bool IsApart(GVector2 start, GVector2 end, GVector2 opposite, GVector2 middle, float side)
    {
        GVector2 across = (end - start).Orthogonal();
        float inside = MathF.Sign(across.Dot(opposite - start));
        return (across.Dot(middle - start) * inside) + ((MathF.Abs(across.X) + MathF.Abs(across.Y)) * side / 2) <= 0;
    }

    private int NumberOf(GVector2 point)
    {
        if (!_numbers.TryGetValue(point, out int number))
        {
            number = _points.Count;
            _numbers.Add(point, number);
            _points.Add(point);
            _offsets.Add(GVector2.Zero);
        }
        return number;
    }

    // It is longer by half of its width at each end, so that two that meet at a corner leave no notch.
    private void AddLine(GVector2 start, GVector2 end)
    {
        GVector2 along = (end - start).Normalized(), across = along.Orthogonal();
        if (along == GVector2.Zero)
        {
            return;
        }
        int first = _points.Count;
        _points.AddRange([start, start, end, end]);
        _offsets.AddRange([-along - across, -along + across, along + across, along - across]);
        _indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
    }
}
