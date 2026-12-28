// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Characters.Inventories;

/// <summary>A grid for items, which can be divided into pages of the same size. No item lies across two of them. The rows go on from page to page.</summary>
public readonly record struct ItemGrid
{
    /// <summary>A grid.</summary>
    /// <param name="width">Its columns.</param>
    /// <param name="height">Its rows, those of all pages together.</param>
    /// <param name="rowsPerPage">The rows of each page, or null for a grid that is one page.</param>
    /// <exception cref="ArgumentException">The rows are no whole number of pages.</exception>
    public ItemGrid(int width, int height, int? rowsPerPage = null)
    {
        if (rowsPerPage is { } rows && (rows <= 0 || height % rows != 0))
        {
            throw new ArgumentException($"A grid of {height} rows is no whole number of pages of {rows} rows.", nameof(rowsPerPage));
        }
        (Width, Height, RowsPerPage) = (width, height, rowsPerPage);
    }

    /// <summary>The columns.</summary>
    public int Width { get; }

    /// <summary>The rows of all pages together.</summary>
    public int Height { get; }

    /// <summary>The rows of each page, or null for a grid that is one page.</summary>
    public int? RowsPerPage { get; }

    /// <summary>How many pages there are.</summary>
    public int Pages => RowsPerPage is { } rows ? Height / rows : 1;

    /// <summary>The columns and the rows, without the pages.</summary>
    public GridSize Size => new(Width, Height);

    /// <summary>A grid of this size that is one page.</summary>
    public static implicit operator ItemGrid(GridSize size) => FromGridSize(size);

    /// <summary>A grid of this size that is one page.</summary>
    public static ItemGrid FromGridSize(GridSize size) => new(size.Width, size.Height);
}
