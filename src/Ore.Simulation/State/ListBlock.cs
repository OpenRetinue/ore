// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.State;

/// <summary>Where the entries of one list are. A block has room for a power of two of them.</summary>
internal readonly record struct ListBlock(int Start, int SizeExponent, int Count)
{
    public int Capacity => 1 << SizeExponent;

    /// <summary>The smallest exponent whose block has room for <paramref name="count"/> entries.</summary>
    public static int ExponentFor(int count) => BitOperations.Log2(BitOperations.RoundUpToPowerOf2((uint)count));
}
