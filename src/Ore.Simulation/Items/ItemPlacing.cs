// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Which cells items get in a change, for a room that has cells.</summary>
public sealed class ItemPlacing
{
    private readonly List<(EntityId Item, EntityId Holder, GridCell? Cell)> _cells = [];

    internal ItemPlacing(PlannedMoves plan) => Plan = plan;

    internal PlannedMoves Plan { get; }

    /// <summary>The items that get another cell, with who carries them, or null for one that has none from then on.</summary>
    internal IReadOnlyList<(EntityId Item, EntityId Holder, GridCell? Cell)> Cells => _cells;

    /// <summary>Whether an item is one of those that move. It has no cell then until it gets one.</summary>
    /// <param name="item">The item.</param>
    /// <param name="wanted">The cell that was asked for, or null for any.</param>
    public bool IsMoved(in HeldItem item, out GridCell? wanted)
    {
        int index = Plan.IndexOf(item.Item, item.IsPart);
        wanted = index < 0 ? null : Plan.Places[index].Move.Cell;
        return index >= 0;
    }

    /// <summary>Whether an item may stay without a cell, by <see cref="ItemMove.MayWait"/>.</summary>
    internal bool MayWait(in HeldItem item) => Plan.IndexOf(item.Item, item.IsPart) is >= 0 and int index && Plan.Places[index].Move.MayWait;

    /// <summary>Gives an item that the holder carries afterwards a cell. It counts if the change happens.</summary>
    public void Put(in HeldItem item, GridCell cell) => _cells.Add((Plan.IdOf(item.Item, item.IsPart), item.Holder, cell));

    /// <summary>Takes the cell of an item that the holder carries, and that takes no place.</summary>
    internal void Clear(in HeldItem item) => _cells.Add((Plan.IdOf(item.Item, item.IsPart), item.Holder, null));
}
