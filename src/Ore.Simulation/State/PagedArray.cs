// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>An array without an end that grows by a page of a fixed size, so that no step copies all of it. What was never written is the default.</summary>
internal sealed class PagedArray<T>
    where T : struct
{
    // Small, since each kind of state has pages of its own wherever one entity among these slots has it.
    private const int PageBits = 6;
    private const int PageSize = 1 << PageBits;

    // A page exists once something in it was needed.
    private T[]?[] _pages = [];

    public T Get(int index)
    {
        T[]?[] pages = _pages;
        int page = index >> PageBits;
        return (uint)page < (uint)pages.Length && pages[page] is { } values ? values[index & (PageSize - 1)] : default;
    }

    /// <summary>The place of an index, whose page it makes.</summary>
    public ref T At(int index)
    {
        int page = index >> PageBits;
        if (page >= _pages.Length)
        {
            Array.Resize(ref _pages, Math.Max(page + 1, _pages.Length * 2));
        }
        return ref (_pages[page] ??= new T[PageSize])[index & (PageSize - 1)];
    }
}
