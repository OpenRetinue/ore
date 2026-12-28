// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>The entries of every list of one kind. Blocks that were given back are used again.</summary>
internal sealed class ListPool<T>
    where T : struct
{
    private const int SizeCount = 31;

    // Of one piece, which is small enough to be made in any step.
    private const int PieceExponent = 6;
    private const int PieceLength = 1 << PieceExponent;

    private readonly Stack<int>[] _freeBlocks = new Stack<int>[SizeCount];
    private readonly int[] _blocksOfSize = new int[SizeCount];

    // A piece never moves, since a table that doubles copies all lists in one step. A block longer than a piece has one of its own.
    private readonly List<ListEntry<T>[]> _pieces = [];
    private int _end;

    /// <summary>The entries in a block. The span holds until the block is returned.</summary>
    public Span<ListEntry<T>> EntriesOf(ListBlock block) =>
        _pieces[block.Start >> PieceExponent].AsSpan(block.Start & (PieceLength - 1), block.Count);

    /// <summary>A block with room for <paramref name="count"/> entries, which are all empty.</summary>
    public ListBlock Rent(int count)
    {
        int exponent = ListBlock.ExponentFor(count);
        if (_freeBlocks[exponent] is { } free && free.TryPop(out int start))
        {
            return new ListBlock(start, exponent, count);
        }
        int capacity = 1 << exponent;
        if (_end + capacity > _pieces.Count * PieceLength)
        {
            _end = checked(_pieces.Count * PieceLength);
            _pieces.Add(new ListEntry<T>[Math.Max(capacity, PieceLength)]);
        }
        ListBlock block = new(_end, exponent, count);
        _end += Math.Min(capacity, PieceLength);
        // Room to take back every block of this size, so that a return never grows the stack.
        Stack<int> blocks = _freeBlocks[exponent] ??= new Stack<int>();
        blocks.EnsureCapacity(++_blocksOfSize[exponent]);
        return block;
    }

    public void Return(ListBlock block)
    {
        EntriesOf(block).Clear();
        _freeBlocks[block.SizeExponent]!.Push(block.Start);
    }
}
