// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Regions;

namespace Ore.Simulation.Exploration;

/// <summary>Which layer a square belongs to, from the pieces of the regions. It is the same for all worlds of a game and never changes once it is made, so any thread may ask it.</summary>
internal sealed class ExploredGround
{
    private const float LeastOverlap = 0.01f;

    // The pieces are found by cells of so many squares, larger where the world is so wide that there would be too many cells.
    private const int LeastCellSquares = 8;
    private const int MostCellsAlong = 256;

    private readonly RegionMap _map;
    private readonly float _side;
    private readonly int[] _layerOfPiece;
    private readonly SquareArea _all = SquareArea.None;
    private readonly int _cellSquares;
    private readonly int[][] _piecesOfCell;
    private readonly Dictionary<ExploredLayer, int> _numbers = [];

    public ExploredGround(RegionMap map, float side)
    {
        (_map, _side) = (map, side);
        _layerOfPiece = new int[map.Pieces.Count];
        List<ExploredLayer> layers = [];
        List<SquareArea> bounds = [];
        for (int number = 0; number < _layerOfPiece.Length; number++)
        {
            Piece piece = map.GetPiece(number);
            ExploredLayer layer = new(map.GetRegionName(map.RegionOf(number)), piece.Floor);
            if (!_numbers.TryGetValue(layer, out int found))
            {
                found = layers.Count;
                _numbers.Add(layer, found);
                layers.Add(layer);
                bounds.Add(SquareArea.None);
            }
            _layerOfPiece[number] = found;
            bounds[found] = bounds[found].With(SquareOf(piece.Min.X), SquareOf(piece.Min.Z)).With(LastSquare(piece.Min.X, piece.Max.X), LastSquare(piece.Min.Z, piece.Max.Z));
            _all = _all.With(SquareOf(piece.Min.X), SquareOf(piece.Min.Z)).With(SquareOf(piece.Max.X), SquareOf(piece.Max.Z));
        }
        Layers = [.. layers];
        Bounds = [.. bounds];
        _cellSquares = _layerOfPiece.Length == 0 ? 1 : Math.Max(LeastCellSquares, (Math.Max(_all.Width, _all.Depth) + MostCellsAlong - 1) / MostCellsAlong);
        _piecesOfCell = MakeCells();
    }

    public ExploredLayer[] Layers { get; }

    public SquareArea[] Bounds { get; }

    public int SquareOf(float along) => (int)MathF.Floor(along / _side);

    public float MiddleOf(int square) => (square + 0.5f) * _side;

    public int Find(in ExploredLayer layer) => _numbers.GetValueOrDefault(layer, -1);

    /// <summary>The layer of the piece that holds a point, by the highest floor below it as for <see cref="RegionMap"/>, or -1.</summary>
    [NoAllocation]
    public int FindLayerAt(Vector3 point) => FindLayer((SquareOf(point.X), SquareOf(point.Z)), new(point.X, point.Z), 0, point.Y, own: -1);

    /// <summary>The layer that a square belongs to for somebody who looks at it from a layer: their own where that has a piece there, and otherwise that of the piece there that holds their height,
    /// so that they see on into the next region and never through the floor. The piece at the middle of the square counts first. It is -1 where neither is.</summary>
    [NoAllocation]
    public int FindLayerSeen(int squareX, int squareZ, float height, int own)
    {
        Vector2 middle = new(MiddleOf(squareX), MiddleOf(squareZ));
        int layer = FindLayer((squareX, squareZ), middle, 0, height, own);
        return layer >= 0 ? layer : FindLayer((squareX, squareZ), middle, (_side / 2) - LeastOverlap, height, own);
    }

    /// <summary>Uncovers the squares of a layer that its pieces reach into.</summary>
    public void AddAll(int layer, Dictionary<(int Layer, int X, int Z), ExploredBlock> blocks)
    {
        for (int number = 0; number < _layerOfPiece.Length; number++)
        {
            if (_layerOfPiece[number] != layer)
            {
                continue;
            }
            Piece piece = _map.GetPiece(number);
            for (int z = SquareOf(piece.Min.Z); z <= LastSquare(piece.Min.Z, piece.Max.Z); z++)
            {
                for (int x = SquareOf(piece.Min.X); x <= LastSquare(piece.Min.X, piece.Max.X); x++)
                {
                    (int, int, int) key = (layer, x >> 3, z >> 3);
                    ExploredBlock block = blocks.TryGetValue(key, out ExploredBlock found) ? found : new(Layers[layer].Region, Layers[layer].Floor, x >> 3, z >> 3);
                    blocks[key] = block.Raise(x & 7, z & 7, ExploredBlock.Whole);
                }
            }
        }
    }

    // One that ends at the border of a square does not reach into the next.
    private int LastSquare(float min, float max) => Math.Max(SquareOf(min), SquareOf(max - LeastOverlap));

    private int[][] MakeCells()
    {
        if (_layerOfPiece.Length == 0)
        {
            return [];
        }
        int along = CellsAlongX;
        var cells = new List<int>?[along * (((_all.Depth - 1) / _cellSquares) + 1)];
        for (int number = 0; number < _layerOfPiece.Length; number++)
        {
            Piece piece = _map.GetPiece(number);
            for (int z = (SquareOf(piece.Min.Z) - _all.MinZ) / _cellSquares; z <= (SquareOf(piece.Max.Z) - _all.MinZ) / _cellSquares; z++)
            {
                for (int x = (SquareOf(piece.Min.X) - _all.MinX) / _cellSquares; x <= (SquareOf(piece.Max.X) - _all.MinX) / _cellSquares; x++)
                {
                    (cells[(z * along) + x] ??= []).Add(number);
                }
            }
        }
        return [.. cells.Select(static cell => cell?.ToArray() ?? [])];
    }

    private int CellsAlongX => ((_all.Width - 1) / _cellSquares) + 1;

    // Asks about the ground up to half a side around a middle, which lies in the square.
    private int FindLayer((int X, int Z) square, Vector2 middle, float half, float height, int own)
    {
        if (square.X < _all.MinX || square.X > _all.MaxX || square.Z < _all.MinZ || square.Z > _all.MaxZ)
        {
            return -1;
        }
        int best = -1;
        float bestFloor = float.NegativeInfinity;
        foreach (int number in _piecesOfCell[((square.Z - _all.MinZ) / _cellSquares * CellsAlongX) + ((square.X - _all.MinX) / _cellSquares)])
        {
            Piece piece = _map.GetPiece(number);
            if (piece.Min.X > middle.X + half || piece.Max.X < middle.X - half || piece.Min.Z > middle.Y + half || piece.Max.Z < middle.Y - half)
            {
                continue;
            }
            if (_layerOfPiece[number] == own)
            {
                return own;
            }
            if (piece.Min.Y <= height && height <= piece.Max.Y && piece.Min.Y > bestFloor)
            {
                (best, bestFloor) = (_layerOfPiece[number], piece.Min.Y);
            }
        }
        return best;
    }
}
