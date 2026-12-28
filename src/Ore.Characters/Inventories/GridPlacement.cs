// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Characters.Inventories;

/// <summary>
/// Finds room for items in a grid. The caller gives where the other items lie, and puts the item there itself.
/// </summary>
public static class GridPlacement
{
    /// <summary>Whether an area lies in a grid, and there on one page.</summary>
    /// <param name="grid">The grid.</param>
    /// <param name="area">The area.</param>
    public static bool Fits(ItemGrid grid, GridArea area) =>
        area.IsInside(grid.Size) && (grid.RowsPerPage is not { } rows || (area.Row % rows) + area.Size.Height <= rows);

    /// <summary>Counts the items that an area overlaps.</summary>
    /// <param name="items">Where the items lie.</param>
    /// <param name="area">The area.</param>
    /// <param name="first">The index of the first of them, or -1.</param>
    public static int CountOverlaps(ReadOnlySpan<GridArea> items, GridArea area, out int first)
    {
        int count = 0;
        first = -1;
        for (int index = 0; index < items.Length; index++)
        {
            if (items[index].Overlaps(area) && count++ == 0)
            {
                first = index;
            }
        }
        return count;
    }

    /// <summary>Finds the first free place for an item.</summary>
    /// <param name="grid">The grid. Its pages are filled one after the other.</param>
    /// <param name="items">Where the other items lie.</param>
    /// <param name="size">The size of the item.</param>
    /// <param name="scan">The order in which the cells are tried.</param>
    /// <param name="place">Where the item fits.</param>
    public static bool TryFindPlace(
        ItemGrid grid, ReadOnlySpan<GridArea> items, GridSize size, GridScan scan, out GridArea place)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        int columns = Math.Max(0, grid.Width - size.Width + 1);
        int rowsPerPage = grid.RowsPerPage ?? grid.Height;
        int rows = Math.Max(0, rowsPerPage - size.Height + 1);
        for (int page = 0; page < grid.Pages; page++)
        {
            for (int index = 0; index < columns * rows; index++)
            {
                // The result may be one of the items, so it is written last.
                (int column, int row) = scan == GridScan.RowByRow ? (index % columns, index / columns) : (index / rows, index % rows);
                GridArea area = new(column, (page * rowsPerPage) + row, size);
                if (CountOverlaps(items, area, out _) == 0)
                {
                    place = area;
                    return true;
                }
            }
        }
        place = default;
        return false;
    }

    /// <summary>
    /// Finds places for all items in an empty grid, or returns false. Each item in turn takes the first free place, so
    /// another order or scan may succeed where one fails.
    /// </summary>
    /// <param name="grid">The grid. Its pages are filled one after the other.</param>
    /// <param name="sizes">The sizes of the items.</param>
    /// <param name="order">The index of every item once, in the order in which they are placed.</param>
    /// <param name="scan">The order in which the cells are tried.</param>
    /// <param name="places">Gets the place of each item, by its index. It has no meaning when they do not fit.</param>
    /// <exception cref="ArgumentException">The order does not name every item once.</exception>
    public static bool TryPack(
        ItemGrid grid, ReadOnlySpan<GridSize> sizes, ReadOnlySpan<int> order, GridScan scan, Span<GridArea> places)
    {
        if (order.Length != sizes.Length || places.Length != sizes.Length)
        {
            throw new ArgumentException(
                $"{sizes.Length} items have {order.Length} places in the order, and room for {places.Length} results.");
        }
        if (CountCells(sizes) > (long)grid.Width * grid.Height)
        {
            return false;
        }
        // An item that has no place yet has no size, so it overlaps nothing.
        places.Clear();
        foreach (int item in order)
        {
            if ((uint)item >= (uint)sizes.Length || places[item] != default)
            {
                throw new ArgumentException(
                    $"The order names the item {item}, which does not exist or has its place already.", nameof(order));
            }
            if (!TryFindPlace(grid, places, sizes[item], scan, out places[item]))
            {
                return false;
            }
        }
        return true;
    }

    private static long CountCells(ReadOnlySpan<GridSize> sizes)
    {
        long cells = 0;
        foreach (GridSize size in sizes)
        {
            cells += (long)size.Width * size.Height;
        }
        return cells;
    }
}
