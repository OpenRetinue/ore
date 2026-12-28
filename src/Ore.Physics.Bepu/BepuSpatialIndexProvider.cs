// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using BepuUtilities.Memory;

namespace Ore.Physics.Bepu;

/// <summary>
/// Makes spatial indexes that keep each layer in a bounding volume tree of Bepu, whose memory lies outside the managed heap.
/// It frees everything that its indexes hold at its <see cref="Dispose"/>, so make one for a world or a batch of worlds and
/// dispose it when they are done.
/// </summary>
public sealed class BepuSpatialIndexProvider : ISpatialIndexProvider, IDisposable
{
    private readonly List<BepuSpatialIndex> _indexes = [];

    internal BufferPool Pool { get; } = new();

    internal bool IsDisposed { get; private set; }

    /// <summary>Makes an index that this provider frees when it is disposed. After that it is an <see cref="ObjectDisposedException"/>.</summary>
    public ISpatialIndex CreateIndex()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        BepuSpatialIndex index = new(this);
        _indexes.Add(index);
        return index;
    }

    /// <summary>Frees every index that it made. A second call does nothing.</summary>
    public void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }
        IsDisposed = true;
        foreach (BepuSpatialIndex index in _indexes)
        {
            index.Free();
        }
        _indexes.Clear();
        Pool.Clear();
    }
}
