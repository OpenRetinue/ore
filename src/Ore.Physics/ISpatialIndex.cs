// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Physics;

/// <summary>
/// Keeps bounds by key and finds those that overlap a box, for a <see cref="BroadPhase"/>. It is not saved: after a load the
/// world adds its bodies again. The order in which it finds them is its own, so with <see cref="BroadPhaseOrder.None"/> a save
/// played on with another index may differ wherever that order is used.
/// </summary>
public interface ISpatialIndex
{
    /// <param name="key">A key that is not in use.</param>
    /// <param name="bounds">Where the entry is.</param>
    /// <param name="layer">From 0 to 31.</param>
    /// <exception cref="ArgumentException">The key is in use.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The layer is not from 0 to 31.</exception>
    void Add(ulong key, in BoundingBox bounds, int layer);

    /// <param name="key">A key in use.</param>
    /// <param name="bounds">Where the entry is now.</param>
    /// <exception cref="ArgumentException">The key is not in use.</exception>
    void Move(ulong key, in BoundingBox bounds);

    /// <param name="key">A key in use.</param>
    /// <exception cref="ArgumentException">The key is not in use.</exception>
    void Remove(ulong key);

    /// <summary>Gives every entry in the layers whose bounds overlap a box, in any order.</summary>
    /// <param name="bounds">The box.</param>
    /// <param name="layerMask">One bit for each layer to look in, the lowest for layer 0.</param>
    /// <param name="found">Gets each entry.</param>
    void FindOverlaps<TFound>(in BoundingBox bounds, uint layerMask, ref TFound found)
        where TFound : struct, ISpatialIndexFound;
}
