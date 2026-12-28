// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Characters.Inventories;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>A grid in which each item that is carried takes a rectangle of cells. What is worn or inside a bag takes none.</summary>
/// <remarks>
/// Items keep their cells. If the grid gets smaller, such as by taking off a backpack, those that lie outside or across two pages get other cells, and the
/// change is refused if there are none. Whatever had no cell before the change is no reason to refuse it, but nothing new comes in
/// meanwhile. <see cref="ItemMove.MayWait"/> lets one item be without.
/// </remarks>
public abstract class GridRoom : ItemRoom
{
    /// <summary>The order in which cells are tried for an item that has not asked for one.</summary>
    protected virtual GridScan Scan => GridScan.RowByRow;

    /// <summary>Whether all that is carried is laid out anew when something finds no free place, so that a grid is full only if its cells are. What
    /// lies in it moves then. An item that asks for a cell of its own never causes it, and is refused.</summary>
    protected virtual bool PacksAnew => false;

    /// <summary>The size of the grid of a holder.</summary>
    /// <param name="holder">The holder.</param>
    /// <param name="items">What it has when the grid has this size, which need not be what it has now. A backpack that enlarges the grid is
    /// worn in this list or not.</param>
    /// <param name="world">Reads anything else.</param>
    protected abstract GridSize GetGridSize(EntityId holder, ReadOnlySpan<HeldItem> items, WorldView world);

    /// <summary>The rows of each page if the grid is divided into pages, across which no item lies, or null for one page. The rows of <see cref="GetGridSize"/> are a whole
    /// number of pages, or the change throws.</summary>
    /// <param name="holder">The holder.</param>
    /// <param name="items">What it has then, as for <see cref="GetGridSize"/>.</param>
    /// <param name="world">Reads anything else.</param>
    protected virtual int? GetRowsPerPage(EntityId holder, ReadOnlySpan<HeldItem> items, WorldView world) => null;

    /// <summary>The cells that an item takes, or null for one that takes none and always has room, such as money. One that had a cell loses it
    /// with the next change.</summary>
    protected abstract GridSize? GetItemSize(EntityId item, WorldView world);

    internal ItemGrid ReadGrid(EntityId holder, ReadOnlySpan<HeldItem> items, WorldView world)
    {
        GridSize size = GetGridSize(holder, items, world);
        return new(size.Width, size.Height, GetRowsPerPage(holder, items, world));
    }

    internal GridSize? ReadSize(EntityId item, WorldView world) => GetItemSize(item, world);

    /// <inheritdoc/>
    protected internal sealed override Refusal? Find(in RoomChange change, ItemPlacing placing)
    {
        ArgumentNullException.ThrowIfNull(placing);
        Refusal? refusal = FindFree(change, placing, out bool waits);
        return (refusal is null && !waits) || (PacksAnew && TryPack(change, placing)) ? null : refusal;
    }

    // Lays out all that is carried in the empty grid. The cells that it puts come after those of the attempt before, and count. It depends on nothing but the change, so a check and the landing find the same.
    private bool TryPack(in RoomChange change, ItemPlacing placing)
    {
        WorldView world = change.World;
        List<HeldItem> items = [];
        List<GridSize> sizes = [];
        foreach (HeldItem held in change.After)
        {
            if (held.Holder != change.Holder || !held.Slots.IsEmpty)
            {
                continue;
            }
            if (GetItemSize(held.Item, world) is not { } size)
            {
                continue;
            }
            if (placing.IsMoved(held, out GridCell? wanted) && wanted is not null)
            {
                return false;
            }
            items.Add(held);
            sizes.Add(size);
        }
        ItemGrid grid = ReadGrid(change.Holder, change.After, world);
        GridArea[] places = new GridArea[items.Count];
        int[] largest = [.. Enumerable.Range(0, items.Count).OrderByDescending(index => sizes[index].Width * sizes[index].Height)];
        ReadOnlySpan<GridSize> all = CollectionsMarshal.AsSpan(sizes);
        if (!GridPlacement.TryPack(grid, all, largest, GridScan.RowByRow, places)
            && !GridPlacement.TryPack(grid, all, largest, GridScan.ColumnByColumn, places))
        {
            return false;
        }
        for (int index = 0; index < items.Count; index++)
        {
            GridCell cell = new(places[index].Column, places[index].Row);
            if (placing.IsMoved(items[index], out _) || !world.TryGetCell(items[index].Item, out GridCell now) || now != cell)
            {
                placing.Put(items[index], cell);
            }
        }
        return true;
    }

    private Refusal? FindFree(in RoomChange change, ItemPlacing placing, out bool waits)
    {
        waits = false;
        WorldView world = change.World;
        ItemGrid grid = ReadGrid(change.Holder, change.After, world);
        ItemGrid gridBefore = ReadGrid(change.Holder, change.Before, world);
        using RentedList<GridArea> areas = new();
        using RentedList<(HeldItem Item, GridSize Size, bool HadCell)> withoutPlace = new();
        using RentedList<(HeldItem Item, GridSize Size, GridCell? Wanted)> asking = new();
        // The functions below cannot use what is rented itself.
        (List<GridArea> taken, var homeless, var arriving) = (areas.List, withoutPlace.List, asking.List);
        foreach (HeldItem held in change.After)
        {
            if (held.Holder != change.Holder || !held.Slots.IsEmpty)
            {
                continue;
            }
            if (GetItemSize(held.Item, world) is not { } size)
            {
                if (world.TryGetCell(held.Item, out _))
                {
                    placing.Clear(held);
                }
                continue;
            }
            if (placing.IsMoved(held, out GridCell? wanted))
            {
                arriving.Add((held, size, wanted));
                continue;
            }
            bool hasCell = world.TryGetCell(held.Item, out GridCell cell);
            GridArea area = new(cell.Column, cell.Row, size);
            if (hasCell && GridPlacement.Fits(grid, area))
            {
                taken.Add(area);
            }
            else
            {
                homeless.Add((held, size, hasCell && GridPlacement.Fits(gridBefore, area)));
            }
        }
        // Those who asked for a cell come first, so that nothing is put there before.
        foreach ((HeldItem item, GridSize size, GridCell? wanted) in arriving)
        {
            if (wanted is { } cell)
            {
                GridArea area = new(cell.Column, cell.Row, size);
                if (!GridPlacement.Fits(grid, area) || GridPlacement.CountOverlaps(CollectionsMarshal.AsSpan(taken), area, out _) > 0)
                {
                    return NoRoom(item);
                }
                Put(item, area);
            }
        }
        bool isFull = false;
        foreach ((HeldItem item, GridSize size, bool hadCell) in homeless)
        {
            if (TryFind(size, out GridArea area))
            {
                Put(item, area);
            }
            else if (hadCell)
            {
                return NoRoom(item);
            }
            else
            {
                isFull = true;
            }
        }
        foreach ((HeldItem item, GridSize size, GridCell? wanted) in arriving)
        {
            if (isFull && !(world.TryGetHolder(item.Item, out EntityId from) && from == change.Holder))
            {
                return NoRoom(item);
            }
            if (wanted is null && !placing.MayWait(item))
            {
                if (!TryFind(size, out GridArea area))
                {
                    return NoRoom(item);
                }
                Put(item, area);
            }
        }
        foreach ((HeldItem item, GridSize size, _) in arriving)
        {
            if (!placing.MayWait(item))
            {
                continue;
            }
            if (TryFind(size, out GridArea area))
            {
                Put(item, area);
            }
            else if (isFull || waits)
            {
                return NoRoom(item);
            }
            else
            {
                waits = true;
            }
        }
        return null;

        bool TryFind(GridSize size, out GridArea area) =>
            GridPlacement.TryFindPlace(grid, CollectionsMarshal.AsSpan(taken), size, Scan, out area);

        void Put(in HeldItem item, GridArea area)
        {
            taken.Add(area);
            placing.Put(item, new(area.Column, area.Row));
        }
    }

    private static Refusal NoRoom(in HeldItem item) => new("there is no room for it") { Kind = ItemRefusals.NoRoom, About = item.Item };
}
