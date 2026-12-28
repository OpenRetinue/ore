// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.State;

/// <summary>A set of slots that gives the lowest first.</summary>
internal sealed class SlotBits
{
    private const int WordBits = 64;

    private readonly PagedArray<ulong> _words = new();

    // Every slot of the set is in a word from the first on and before the end.
    private int _first;
    private int _end;

    public void Add(int slot)
    {
        int word = slot / WordBits;
        _words.At(word) |= 1ul << (slot % WordBits);
        (_first, _end) = _first == _end ? (word, word + 1) : (Math.Min(_first, word), Math.Max(_end, word + 1));
    }

    public bool TryTakeLowest(out int slot)
    {
        for (; _first < _end; _first++)
        {
            ulong word = _words.Get(_first);
            if (word != 0)
            {
                slot = (_first * WordBits) + BitOperations.TrailingZeroCount(word);
                _words.At(_first) = word & (word - 1);
                return true;
            }
        }
        slot = -1;
        return false;
    }
}
