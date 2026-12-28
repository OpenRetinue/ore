// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Regions;

/// <summary>Finds pieces over a point without a look at each, for checks of content that ask for many points. The pieces are halved again and again, each
/// half with the box that holds it.</summary>
internal sealed class PiecesByPlace
{
    private const int MostInLeaf = 8;

    private readonly Piece[] _pieces;
    private readonly Node? _root;

    public PiecesByPlace(IEnumerable<Piece> pieces)
    {
        _pieces = [.. pieces];
        _root = _pieces.Length == 0 ? null : Build(0, _pieces.Length);
    }

    /// <summary>Finds the pieces in whose box a point lies.</summary>
    public List<Piece> FindAt(Vector3 point)
    {
        List<Piece> found = [];
        if (_root is not null)
        {
            AddAt(_root, point, found);
        }
        return found;
    }

    private void AddAt(Node node, Vector3 point, List<Piece> found)
    {
        if (!(point.X >= node.Min.X && point.X <= node.Max.X && point.Z >= node.Min.Y && point.Z <= node.Max.Y))
        {
            return;
        }
        if (node.Halves is { } halves)
        {
            AddAt(halves.First, point, found);
            AddAt(halves.Second, point, found);
            return;
        }
        found.AddRange(_pieces[node.From..node.To].Where(piece => piece.Holds(point)));
    }

    private Node Build(int from, int to)
    {
        (Vector2 min, Vector2 max) = (new(float.PositiveInfinity), new(float.NegativeInfinity));
        foreach (Piece piece in _pieces.AsSpan(from, to - from))
        {
            min = Vector2.Min(min, new(piece.Min.X, piece.Min.Z));
            max = Vector2.Max(max, new(piece.Max.X, piece.Max.Z));
        }
        if (to - from <= MostInLeaf)
        {
            return new(min, max, from, to, null);
        }
        bool isAlongX = max.X - min.X > max.Y - min.Y;
        _pieces.AsSpan(from, to - from).Sort((one, other) =>
            isAlongX ? (one.Min.X + one.Max.X).CompareTo(other.Min.X + other.Max.X) : (one.Min.Z + one.Max.Z).CompareTo(other.Min.Z + other.Max.Z));
        int middle = from + ((to - from) / 2);
        return new(min, max, from, to, (Build(from, middle), Build(middle, to)));
    }

    // The corners are X and Z of the world.
    private sealed record Node(Vector2 Min, Vector2 Max, int From, int To, (Node First, Node Second)? Halves);
}
