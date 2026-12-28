// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using BepuPhysics.Trees;
using BepuUtilities;

namespace Ore.Physics.Bepu;

/// <summary>One tree for each layer in use. The trees follow each move at once; they are refined when about as many moves as
/// they have leaves have been made since the last time, at the next query.</summary>
internal sealed class BepuSpatialIndex(BepuSpatialIndexProvider provider) : ISpatialIndex
{
    private const int LayerCount = 32;

    private readonly Layer?[] _layers = new Layer?[LayerCount];
    private readonly Dictionary<ulong, Place> _places = new(SpatialKeyComparer.Instance);
    private int _refinements;

    public void Add(ulong key, in BoundingBox bounds, int layer)
    {
        ObjectDisposedException.ThrowIf(provider.IsDisposed, provider);
        ArgumentOutOfRangeException.ThrowIfNegative(layer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layer, LayerCount);
        if (_places.ContainsKey(key))
        {
            throw new ArgumentException($"The key {key} is in use.", nameof(key));
        }
        Layer added = _layers[layer] ??= new Layer(provider);
        _places.Add(key, new Place(layer, added.Add(key, bounds)));
    }

    public void Move(ulong key, in BoundingBox bounds)
    {
        ObjectDisposedException.ThrowIf(provider.IsDisposed, provider);
        if (!_places.TryGetValue(key, out Place place))
        {
            throw new ArgumentException($"The key {key} is not in use.", nameof(key));
        }
        _layers[place.Layer]!.Move(place.Leaf, bounds);
    }

    public void Remove(ulong key)
    {
        ObjectDisposedException.ThrowIf(provider.IsDisposed, provider);
        if (!_places.Remove(key, out Place place))
        {
            throw new ArgumentException($"The key {key} is not in use.", nameof(key));
        }
        Layer layer = _layers[place.Layer]!;
        if (layer.RemoveAt(place.Leaf) is ulong moved)
        {
            _places[moved] = place;
        }
    }

    public void FindOverlaps<TFound>(in BoundingBox bounds, uint layerMask, ref TFound found)
        where TFound : struct, ISpatialIndexFound
    {
        ObjectDisposedException.ThrowIf(provider.IsDisposed, provider);
        BepuUtilities.BoundingBox box = new(bounds.Min, bounds.Max);
        for (uint layers = layerMask; layers != 0; layers &= layers - 1)
        {
            if (_layers[BitOperations.TrailingZeroCount(layers)] is { Count: > 0 } layer)
            {
                layer.Refine(ref _refinements);
                Leaves<TFound> leaves = new(layer, found);
                layer.Tree.GetOverlaps(box, provider.Pool, ref leaves);
                found = leaves.Found;
            }
        }
    }

    internal void Free()
    {
        foreach (Layer? layer in _layers)
        {
            layer?.Tree.Dispose(provider.Pool);
        }
        Array.Clear(_layers);
        _places.Clear();
    }

    private readonly record struct Place(int Layer, int Leaf);

    private struct Leaves<TFound>(Layer layer, TFound found) : IBreakableForEach<int>
        where TFound : struct, ISpatialIndexFound
    {
        public TFound Found = found;

        public bool LoopBody(int leaf)
        {
            Found.Found(layer.Keys[leaf], layer.Bounds[leaf]);
            return true;
        }
    }

    private sealed class Layer(BepuSpatialIndexProvider provider)
    {
        public Tree Tree = new(provider.Pool, 16);

        public ulong[] Keys { get; private set; } = new ulong[16];

        public BoundingBox[] Bounds { get; private set; } = new BoundingBox[16];

        public int Count => Tree.LeafCount;

        private int _moves;

        public int Add(ulong key, in BoundingBox bounds)
        {
            int leaf = Tree.Add(new BepuUtilities.BoundingBox(bounds.Min, bounds.Max), provider.Pool);
            if (leaf >= Keys.Length)
            {
                ulong[] keys = Keys;
                BoundingBox[] all = Bounds;
                Array.Resize(ref keys, Math.Max(leaf + 1, Keys.Length * 2));
                Array.Resize(ref all, keys.Length);
                (Keys, Bounds) = (keys, all);
            }
            (Keys[leaf], Bounds[leaf]) = (key, bounds);
            return leaf;
        }

        public void Move(int leaf, in BoundingBox bounds)
        {
            Tree.UpdateBounds(leaf, bounds.Min, bounds.Max);
            Bounds[leaf] = bounds;
            _moves++;
        }

        // Returns the key of the last leaf, which took the place of the removed one.
        public ulong? RemoveAt(int leaf)
        {
            int moved = Tree.RemoveAt(leaf);
            if (moved < 0)
            {
                return null;
            }
            (Keys[leaf], Bounds[leaf]) = (Keys[moved], Bounds[moved]);
            return Keys[leaf];
        }

        public void Refine(ref int refinements)
        {
            if (_moves >= Count && Count > 2)
            {
                Tree.RefitAndRefine(provider.Pool, refinements++, 1f);
                _moves = 0;
            }
        }
    }
}
