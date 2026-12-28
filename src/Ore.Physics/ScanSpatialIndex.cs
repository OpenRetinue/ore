// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;

namespace Ore.Physics;

/// <summary>Tests every entry of a layer, which is fastest for few entries and the default of a <see cref="BroadPhase"/>. It finds
/// them in the order of their layers, and within one in the order of adding, except that the last takes the place of a removed one.
/// </summary>
public sealed class ScanSpatialIndex : ISpatialIndex
{
    private const int LayerCount = 32;

    private readonly Dictionary<ulong, Place> _places = new(SpatialKeyComparer.Instance);
    private readonly Layer[] _layers = new Layer[LayerCount];

    /// <summary>Makes an empty index.</summary>
    public ScanSpatialIndex()
    {
        for (int i = 0; i < LayerCount; i++)
        {
            _layers[i] = new Layer();
        }
    }

    /// <inheritdoc />
    public void Add(ulong key, in BoundingBox bounds, int layer)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(layer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layer, LayerCount);
        if (!_places.TryAdd(key, new Place(layer, _layers[layer].Count)))
        {
            throw new ArgumentException($"The key {key} is in use.", nameof(key));
        }
        _layers[layer].Add(key, bounds);
    }

    /// <inheritdoc />
    public void Move(ulong key, in BoundingBox bounds)
    {
        if (!_places.TryGetValue(key, out Place place))
        {
            throw new ArgumentException($"The key {key} is not in use.", nameof(key));
        }
        _layers[place.Layer].Bounds[place.Index] = bounds;
    }

    /// <inheritdoc />
    public void Remove(ulong key)
    {
        if (!_places.Remove(key, out Place place))
        {
            throw new ArgumentException($"The key {key} is not in use.", nameof(key));
        }
        Layer layer = _layers[place.Layer];
        layer.RemoveAt(place.Index);
        if (place.Index < layer.Count)
        {
            _places[layer.Keys[place.Index]] = place;
        }
    }

    /// <inheritdoc />
    public void FindOverlaps<TFound>(in BoundingBox bounds, uint layerMask, ref TFound found)
        where TFound : struct, ISpatialIndexFound
    {
        for (uint layers = layerMask; layers != 0; layers &= layers - 1)
        {
            Layer layer = _layers[BitOperations.TrailingZeroCount(layers)];
            ReadOnlySpan<BoundingBox> all = layer.Bounds.AsSpan(0, layer.Count);
            for (int i = 0; i < all.Length; i++)
            {
                // One comparison for all axes, since most entries fail it and it cannot be foretold on which axis.
                if (!(Vector3.GreaterThanAny(all[i].Min, bounds.Max) | Vector3.LessThanAny(all[i].Max, bounds.Min)))
                {
                    found.Found(layer.Keys[i], all[i]);
                }
            }
        }
    }

    private readonly record struct Place(int Layer, int Index);

    private sealed class Layer
    {
        public int Count { get; private set; }

        public ulong[] Keys { get; private set; } = [];

        public BoundingBox[] Bounds { get; private set; } = [];

        public void Add(ulong key, in BoundingBox bounds)
        {
            if (Count == Keys.Length)
            {
                int capacity = Math.Max(16, Count * 2);
                ulong[] keys = Keys;
                BoundingBox[] allBounds = Bounds;
                Array.Resize(ref keys, capacity);
                Array.Resize(ref allBounds, capacity);
                Keys = keys;
                Bounds = allBounds;
            }
            Keys[Count] = key;
            Bounds[Count++] = bounds;
        }

        // The last entry takes the place of the removed one.
        public void RemoveAt(int index)
        {
            Count--;
            Keys[index] = Keys[Count];
            Bounds[index] = Bounds[Count];
        }
    }
}
