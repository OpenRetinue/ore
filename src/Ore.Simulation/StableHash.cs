// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation;

/// <summary>A hash of a text, FNV-1a over its letters. It is the same on every machine and in each run, unlike that of a string, so a save can hold it.</summary>
public static class StableHash
{
    private const ulong Start = 14695981039346656037;
    private const ulong Factor = 1099511628211;

    /// <summary>The hash of a text.</summary>
    [NoAllocation]
    public static ulong Of(ReadOnlySpan<char> text) => Add(Start, text);

    /// <summary>The hash of a text to which another is added.</summary>
    /// <param name="hash">That of the text before.</param>
    /// <param name="text">What comes after it.</param>
    [NoAllocation]
    public static ulong Add(ulong hash, ReadOnlySpan<char> text)
    {
        foreach (char letter in text)
        {
            hash = (hash ^ letter) * Factor;
        }
        return hash;
    }
}
