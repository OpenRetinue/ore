// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Physics;

/// <summary>Compares the keys of a <see cref="BroadPhase"/> for the tables of an <see cref="ISpatialIndex"/>. The hash of .NET is the same for all keys
/// whose two halves rise together, as those of entities do.</summary>
public sealed class SpatialKeyComparer : IEqualityComparer<ulong>
{
    private SpatialKeyComparer()
    {
    }

    /// <summary>The only one.</summary>
    public static SpatialKeyComparer Instance { get; } = new();

    /// <inheritdoc/>
    public bool Equals(ulong x, ulong y) => x == y;

    /// <inheritdoc/>
    public int GetHashCode(ulong obj) => unchecked(((int)obj * 31) + (int)(obj >> 32));
}
