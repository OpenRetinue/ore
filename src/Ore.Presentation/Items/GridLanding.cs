// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Inventories;
using Ore.Simulation.Items;

namespace Ore.Presentation.Items;

/// <summary>What lies where an item would land.</summary>
public enum LandingKind
{
    /// <summary>Nothing.</summary>
    Free,

    /// <summary>One item, with which it would swap.</summary>
    Swap,

    /// <summary>Several items, which refuse it.</summary>
    CoversSeveral,

    /// <summary>It sticks out of the grid, or out of its page.</summary>
    Outside,
}

/// <summary>An item that lies in a grid.</summary>
/// <param name="Item">The item.</param>
/// <param name="Area">The cells that it takes.</param>
public readonly record struct GridOccupant<TItem>(TItem Item, GridArea Area);

/// <summary>What happens when an item is put on a place in a grid.</summary>
/// <param name="Kind">What lies there.</param>
/// <param name="Area">The cells that it would take.</param>
/// <param name="Covered">The item that it would swap with, and the last one found if there are several.</param>
public readonly record struct Landing<TItem>(LandingKind Kind, GridArea Area, TItem? Covered)
{
    /// <summary>Whether it can land there.</summary>
    public bool IsPossible => Kind is LandingKind.Free or LandingKind.Swap;
}

/// <summary>Works out what lies under an item that is put on a grid: nothing, one item that it swaps with, or several, which refuses it.</summary>
public static class GridLanding
{
    /// <summary>Finds what lies under an item that is put on a cell.</summary>
    /// <param name="grid">The grid.</param>
    /// <param name="occupants">What lies in the grid. The carried item may be among it, and does not block itself.</param>
    /// <param name="carried">The item that is put there.</param>
    /// <param name="size">The cells that it takes.</param>
    /// <param name="cell">Its first column and row.</param>
    public static Landing<TItem> Find<TItem>(ItemGrid grid, ReadOnlySpan<GridOccupant<TItem>> occupants, TItem carried, GridSize size, GridCell cell)
        where TItem : IEquatable<TItem>
    {
        GridArea area = new(cell.Column, cell.Row, size);
        if (!GridPlacement.Fits(grid, area))
        {
            return new(LandingKind.Outside, area, default);
        }
        TItem? covered = default;
        int count = 0;
        foreach (GridOccupant<TItem> other in occupants)
        {
            if (!other.Item.Equals(carried) && other.Area.Overlaps(area))
            {
                covered = other.Item;
                count++;
            }
        }
        return new(count == 0 ? LandingKind.Free : count == 1 ? LandingKind.Swap : LandingKind.CoversSeveral, area, covered);
    }

    /// <summary>The cell whose corner is nearest to the corner of the drawn item, kept inside the page where the item fits at all.</summary>
    /// <param name="grid">The grid.</param>
    /// <param name="size">The cells that the item takes.</param>
    /// <param name="cornerX">How far the corner of the item is from the left edge of the page that is drawn.</param>
    /// <param name="cornerY">How far it is from the upper edge of that page.</param>
    /// <param name="cellPixels">The side of a drawn cell.</param>
    /// <param name="page">Which page is drawn, from 0 on.</param>
    public static GridCell Nearest(ItemGrid grid, GridSize size, float cornerX, float cornerY, float cellPixels, int page = 0)
    {
        int column = (int)MathF.Round(cornerX / cellPixels);
        int row = (int)MathF.Round(cornerY / cellPixels);
        int rowsPerPage = grid.RowsPerPage ?? grid.Height;
        return new(
            Math.Clamp(column, 0, Math.Max(0, grid.Width - size.Width)),
            (page * rowsPerPage) + Math.Clamp(row, 0, Math.Max(0, rowsPerPage - size.Height)));
    }

    /// <summary>Finds every cell where the item could land, on free cells or swapping with one.</summary>
    public static void FindPlaces<TItem>(ItemGrid grid, ReadOnlySpan<GridOccupant<TItem>> occupants, TItem carried, GridSize size, List<GridCell> found)
        where TItem : IEquatable<TItem>
    {
        found.Clear();
        for (int row = 0; row < grid.Height; row++)
        {
            for (int column = 0; column < grid.Width; column++)
            {
                GridCell cell = new(column, row);
                if (Find(grid, occupants, carried, size, cell).IsPossible)
                {
                    found.Add(cell);
                }
            }
        }
    }
}
