// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;

namespace Ore.Physics;

/// <summary>
/// Finds entries by their bounds, which are in metres. It also lists those that a query misses by up to a millimetre,
/// and a bounding box is larger than the shape in it, so whether the shape itself is touched remains to be tested.
/// </summary>
/// <param name="index">Keeps the entries. Without one each query tests every entry of its layers.</param>
public sealed class BroadPhase(ISpatialIndex? index = null)
{
    private const int LayerCount = 32;

    // In metres. Rounding must not hide an entry whose shape is touched, nor list it as further away than it is.
    private const float Margin = 1e-3f;

    private readonly ISpatialIndex _index = index ?? new ScanSpatialIndex();
    private readonly Dictionary<ulong, long> _serials = new(SpatialKeyComparer.Instance);
    private readonly Stack<Found[]> _buffers = new();
    private long _lastSerial;
    private long _removals;

    /// <summary>Adds an entry.</summary>
    /// <param name="key">A key that is not in use.</param>
    /// <param name="bounds">Where the entry is.</param>
    /// <param name="layer">From 0 to 31. A query names the layers it looks in.</param>
    public void Add(ulong key, in BoundingBox bounds, int layer)
    {
        ThrowIfInvalid(bounds);
        ArgumentOutOfRangeException.ThrowIfNegative(layer);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(layer, LayerCount);
        if (_serials.ContainsKey(key))
        {
            throw new ArgumentException($"The key {key} is in use.", nameof(key));
        }
        // The index first, so that what it refuses leaves both as they were.
        _index.Add(key, bounds, layer);
        _serials.Add(key, ++_lastSerial);
    }

    /// <summary>Whether a key is in use.</summary>
    /// <param name="key">The key of an entry.</param>
    public bool Contains(ulong key) => _serials.ContainsKey(key);

    /// <summary>Gives an entry new bounds, in metres.</summary>
    /// <param name="key">The key of the entry.</param>
    /// <param name="bounds">Where the entry is now.</param>
    /// <exception cref="KeyNotFoundException">The key is not in use.</exception>
    public void Move(ulong key, in BoundingBox bounds)
    {
        ThrowIfInvalid(bounds);
        if (!_serials.ContainsKey(key))
        {
            throw new KeyNotFoundException($"The key {key} is not in use.");
        }
        _index.Move(key, bounds);
    }

    /// <summary>Takes an entry out.</summary>
    /// <param name="key">The key of the entry.</param>
    /// <returns>Whether the key was in use.</returns>
    public bool Remove(ulong key)
    {
        if (!_serials.ContainsKey(key))
        {
            return false;
        }
        _index.Remove(key);
        _serials.Remove(key);
        _removals++;
        return true;
    }

    /// <summary>Finds the entries whose bounds touch a sphere.</summary>
    /// <param name="center">The centre of the sphere.</param>
    /// <param name="radius">The radius of the sphere.</param>
    /// <param name="layerMask">One bit for each layer to look in, the lowest for layer 0.</param>
    /// <param name="order">The order of the results.</param>
    public Query OverlapSphere(Vector3 center, float radius, uint layerMask, BroadPhaseOrder order)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(radius);
        Vector3 extent = new(radius + Margin);
        BoundingBox bounds = new(center - extent, center + extent);
        ThrowIfInvalid(bounds);
        return new Query(this, new Search(true, bounds, center, radius + Margin, default), layerMask, order);
    }

    /// <summary>Finds the entries whose bounds a moving box touches on its way.</summary>
    /// <param name="box">The box where it starts.</param>
    /// <param name="displacement">How far it moves. Zero finds what the box touches where it is.</param>
    /// <param name="layerMask">One bit for each layer to look in, the lowest for layer 0.</param>
    /// <param name="order">The order of the results.</param>
    public Query SweepBox(in BoundingBox box, Vector3 displacement, uint layerMask, BroadPhaseOrder order)
    {
        ThrowIfInvalid(box);
        BoundingBox start = new(box.Min - new Vector3(Margin), box.Max + new Vector3(Margin));
        BoundingBox end = new(start.Min + displacement, start.Max + displacement);
        ThrowIfInvalid(end);
        BoundingBox bounds = new(Vector3.Min(start.Min, end.Min), Vector3.Max(start.Max, end.Max));
        Search search = new(false, bounds, start.Min, 0, displacement, start.Max - start.Min);
        return new Query(this, search, layerMask, order);
    }

    internal static void ThrowIfInvalid(in BoundingBox bounds)
    {
        if (!bounds.IsValid)
        {
            throw new ArgumentException($"The bounds are not finite, or a minimum is above its maximum: {bounds}.");
        }
    }

    // A later entry with the same key has a higher serial number than any at the start of the query.
    private bool Has(ulong key, long lastSerial) => _serials.TryGetValue(key, out long serial) && serial <= lastSerial;

    private Found[] Run(in Search search, uint layerMask, BroadPhaseOrder order, out int count)
    {
        if (!_buffers.TryPop(out Found[]? found))
        {
            found = new Found[16];
        }
        Collector collector = new(search, found);
        _index.FindOverlaps(search.Bounds, layerMask, ref collector);
        (found, count) = (collector.Buffer, collector.Count);
        if (order != BroadPhaseOrder.None)
        {
            found.AsSpan(0, count).Sort(order == BroadPhaseOrder.ByKey ? Found.CompareKeys : Found.CompareDistances);
        }
        return found;
    }

    private readonly record struct Found(ulong Key, float Distance, BoundingBox Bounds)
    {
        public static readonly Comparison<Found> CompareKeys = (a, b) => a.Key.CompareTo(b.Key);

        public static readonly Comparison<Found> CompareDistances = (a, b) =>
        {
            int order = a.Distance.CompareTo(b.Distance);
            return order != 0 ? order : CompareKeys(a, b);
        };
    }

    internal readonly record struct Search(
        bool IsSphere, BoundingBox Bounds, Vector3 Origin, float Radius, Vector3 Displacement, Vector3 Size = default)
    {
        // The distance is the square of the one from the centre of a sphere, or the covered fraction of a displacement.
        public bool Touches(in BoundingBox other, out float distance)
        {
            distance = 0;
            // One comparison for all axes, since most entries fail it and it cannot be foretold on which axis.
            if (Vector3.GreaterThanAny(other.Min, Bounds.Max) | Vector3.LessThanAny(other.Max, Bounds.Min))
            {
                return false;
            }
            if (IsSphere)
            {
                distance = Vector3.DistanceSquared(Origin, Vector3.Clamp(Origin, other.Min, other.Max));
                return distance <= Radius * Radius;
            }
            return SweepTouches(other, out distance);
        }

        // The slab method: the moving box touches the other while it does so along all three axes at once.
        private bool SweepTouches(in BoundingBox other, out float enter)
        {
            enter = 0;
            float exit = 1;
            Vector3 low = other.Min - Size - Origin;
            Vector3 high = other.Max - Origin;
            for (int axis = 0; axis < 3; axis++)
            {
                // The bounds of the whole way touch the other, so an axis without movement always does.
                if (Displacement[axis] == 0)
                {
                    continue;
                }
                float first = low[axis] / Displacement[axis];
                float last = high[axis] / Displacement[axis];
                enter = Math.Max(enter, Math.Min(first, last));
                exit = Math.Min(exit, Math.Max(first, last));
            }
            return enter <= exit;
        }
    }

    private struct Collector(Search search, Found[] buffer) : ISpatialIndexFound
    {
        public Found[] Buffer = buffer;
        public int Count;

        public void Found(ulong key, in BoundingBox bounds)
        {
            if (!search.Touches(bounds, out float distance))
            {
                return;
            }
            if (Count == Buffer.Length)
            {
                Array.Resize(ref Buffer, Count * 2);
            }
            Buffer[Count++] = new Found(key, distance, bounds);
        }
    }

    /// <summary>A query for <c>foreach</c>, which runs each time it is listed.</summary>
    public readonly record struct Query
    {
        private readonly BroadPhase _owner;
        private readonly Search _search;
        private readonly uint _layerMask;
        private readonly BroadPhaseOrder _order;

        internal Query(BroadPhase owner, Search search, uint layerMask, BroadPhaseOrder order)
        {
            _owner = owner;
            _search = search;
            _layerMask = layerMask;
            _order = order;
        }

        /// <summary>Runs the query and lists what it finds.</summary>
        /// <returns>The enumerator of the results.</returns>
        public Enumerator GetEnumerator() => new(_owner, _search, _layerMask, _order);
    }

    /// <summary>
    /// Lists the results. Entries may change meanwhile: one that is removed is left out, and one that is added is not
    /// listed.
    /// </summary>
    [SuppressMessage("Design", "CA1815:Override equals and operator equals on value types", Justification = "A foreach enumerator is never compared.")]
    public ref struct Enumerator
    {
        private readonly BroadPhase _owner;
        private Found[]? _found;
        private readonly int _count;
        private readonly long _removals;
        private readonly long _lastSerial;
        private readonly bool _isSweep;
        private int _next;

        internal Enumerator(BroadPhase owner, Search search, uint layerMask, BroadPhaseOrder order)
        {
            _owner = owner;
            _found = owner.Run(search, layerMask, order, out _count);
            _removals = owner._removals;
            _lastSerial = owner._lastSerial;
            _isSweep = !search.IsSphere;
        }

        /// <summary>The entry that was reached.</summary>
        public BroadPhaseHit Current { get; private set; }

        /// <summary>Goes on to the next entry.</summary>
        /// <returns>Whether there is one.</returns>
        public bool MoveNext()
        {
            while (_next < _count)
            {
                Found found = _found![_next++];
                if (_owner._removals == _removals || _owner.Has(found.Key, _lastSerial))
                {
                    Current = new(found.Key, found.Bounds, _isSweep ? found.Distance : 0);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Gives the buffer of the results back, for the next query to use.</summary>
        public void Dispose()
        {
            if (_found is not null)
            {
                _owner._buffers.Push(_found);
                _found = null;
            }
        }
    }
}
