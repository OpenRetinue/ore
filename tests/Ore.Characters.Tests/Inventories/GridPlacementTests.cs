// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Inventories;

namespace Ore.Characters.Tests.Inventories;

[TestClass]
public sealed class GridPlacementTests
{
    [TestMethod]
    [DataRow(GridScan.RowByRow, 2, 0)]
    [DataRow(GridScan.ColumnByColumn, 0, 1)]
    public void FirstFreePlaceDependsOnTheScan(GridScan scan, int column, int row)
    {
        GridArea[] items = [new(0, 0, new(2, 1))];

        Assert.IsTrue(GridPlacement.TryFindPlace(new(4, 3), items, new(1, 2), scan, out GridArea place));

        Assert.AreEqual(new GridArea(column, row, new(1, 2)), place);
    }

    [TestMethod]
    public void ItemNeedsFreeCellsThatLieTogether()
    {
        GridArea[] items = [new(1, 0, new(1, 2)), new(0, 2, new(3, 1))];

        Assert.IsTrue(GridPlacement.TryFindPlace(new(4, 4), items, new(1, 4), GridScan.RowByRow, out GridArea last));
        Assert.AreEqual(new GridArea(3, 0, new(1, 4)), last);
        Assert.IsFalse(GridPlacement.TryFindPlace(new(4, 4), items, new(2, 3), GridScan.RowByRow, out _));
        Assert.IsFalse(GridPlacement.TryFindPlace(new(4, 4), [], new(5, 1), GridScan.ColumnByColumn, out _));
    }

    [TestMethod]
    [DataRow(GridScan.RowByRow, 0, 2)]
    [DataRow(GridScan.ColumnByColumn, 0, 2)]
    public void NoItemLiesAcrossTwoPages(GridScan scan, int column, int row)
    {
        ItemGrid grid = new(2, 4, rowsPerPage: 2);
        GridArea[] items = [new(0, 0, new(2, 1))];

        Assert.IsTrue(GridPlacement.TryFindPlace(grid, items, new(1, 2), scan, out GridArea place));
        Assert.AreEqual(new GridArea(column, row, new(1, 2)), place);
        Assert.IsTrue(GridPlacement.TryFindPlace(grid, [new(0, 0, new(1, 2))], new(1, 1), scan, out place));
        Assert.AreEqual(new GridArea(1, 0, new(1, 1)), place, "One page is filled before the next.");
        Assert.IsFalse(GridPlacement.TryFindPlace(grid, [], new(1, 3), scan, out _), "It is higher than a page.");
        Assert.IsFalse(GridPlacement.Fits(grid, new(0, 1, new(1, 2))));
        Assert.ThrowsExactly<ArgumentException>(static () => new ItemGrid(2, 5, rowsPerPage: 2));
    }

    [TestMethod]
    public void AreasThatOnlyTouchDoNotOverlap()
    {
        GridArea[] items = [new(0, 0, new(2, 2)), new(2, 2, new(2, 2)), new(4, 0, new(1, 1))];

        Assert.AreEqual(0, GridPlacement.CountOverlaps(items, new(2, 0, new(2, 2)), out int first));
        Assert.AreEqual(-1, first);
        Assert.AreEqual(2, GridPlacement.CountOverlaps(items, new(2, 0, new(3, 3)), out first));
        Assert.AreEqual(1, first);
    }

    [TestMethod]
    [DataRow(2, 1, true)]
    [DataRow(3, 1, false)]
    [DataRow(2, 2, false)]
    [DataRow(-1, 0, false)]
    [DataRow(0, -1, false)]
    public void AreaHasToBeInsideTheGrid(int column, int row, bool isInside) =>
        Assert.AreEqual(isInside, new GridArea(column, row, new(2, 3)).IsInside(new(4, 4)));

    // Each long item needs a row, and the small ones break one when they go first.
    [TestMethod]
    public void ItemsFitInOneOrderAndNotInAnother()
    {
        GridSize[] sizes = [new(1, 1), new(3, 1), new(1, 1), new(3, 1)];
        GridArea[] places = new GridArea[4];

        Assert.IsFalse(GridPlacement.TryPack(new(4, 2), sizes, [0, 2, 1, 3], GridScan.RowByRow, places));
        Assert.IsTrue(GridPlacement.TryPack(new(4, 2), sizes, [1, 3, 2, 0], GridScan.RowByRow, places));

        Assert.AreSequenceEqual(
            new GridArea[] { new(3, 1, sizes[0]), new(0, 0, sizes[1]), new(3, 0, sizes[2]), new(0, 1, sizes[3]) }, places);
    }

    [TestMethod]
    [DoNotParallelize]
    public void PackingAllocatesNothing()
    {
        GridSize[] sizes = [new(1, 1), new(3, 1), new(1, 1), new(3, 1)];
        int[] order = [1, 3, 2, 0];
        GridArea[] places = new GridArea[4];

        Assert.AreEqual(0, Allocations.WhenWarm(() => GridPlacement.TryPack(new(4, 2), sizes, order, GridScan.RowByRow, places)));
    }

    [TestMethod]
    public void ItemWithoutSizeIsRefused() =>
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => GridPlacement.TryFindPlace(new(4, 4), [], new(1, 0), GridScan.RowByRow, out _));

    [TestMethod]
    [DataRow(new[] { 0, 0 }, DisplayName = "An item twice")]
    [DataRow(new[] { 0 }, DisplayName = "An item left out")]
    [DataRow(new[] { 0, 2 }, DisplayName = "An item that does not exist")]
    public void OrderHasToNameEveryItemOnce(int[] order) =>
        Assert.ThrowsExactly<ArgumentException>(
            () => GridPlacement.TryPack(
                new(4, 4), [new(1, 1), new(1, 1)], order, GridScan.RowByRow, new GridArea[2]));
}
