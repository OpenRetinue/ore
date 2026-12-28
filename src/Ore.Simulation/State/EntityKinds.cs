// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.State;

/// <summary>
/// Which kinds of state each entity has had, as one bit for each kind. Removing an entity then visits those alone, and
/// not every kind that is declared.
/// </summary>
internal sealed class EntityKinds(int kindCount)
{
    private const int WordBits = 64;

    private readonly int _wordsPerEntity = (kindCount + WordBits - 1) / WordBits;
    private readonly PagedArray<ulong> _words = new();

    public void Add(EntityId entity, int kind)
    {
        _words.At((entity.Slot * _wordsPerEntity) + (kind / WordBits)) |= 1ul << (kind % WordBits);
    }

    /// <summary>Takes one kind from the record of an entity, and returns false when none is left.</summary>
    public bool TryTake(EntityId entity, out int kind)
    {
        int start = entity.Slot * _wordsPerEntity;
        for (int index = start; index < start + _wordsPerEntity; index++)
        {
            ulong word = _words.Get(index);
            if (word != 0)
            {
                kind = ((index - start) * WordBits) + BitOperations.TrailingZeroCount(word);
                _words.At(index) = word & (word - 1);
                return true;
            }
        }
        kind = -1;
        return false;
    }
}
