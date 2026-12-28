// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Characters.Inventories;
using Ore.Presentation.Items;
using Ore.Simulation.Items;

namespace Ore.Presentation.Tests.Items;

[TestClass]
public sealed class GridLandingTests
{
    private static readonly GridSize Grid = new(5, 3);

    private static GridOccupant<string> At(string item, int column, int row, int width = 1, int height = 1) => new(item, new(column, row, new(width, height)));

    [TestMethod]
    public void EmptyPlaceIsFree()
    {
        Landing<string> landing = GridLanding.Find(Grid, [At("ring", 4, 2)], "sword", new(1, 2), new(0, 0));

        Assert.AreEqual(LandingKind.Free, landing.Kind);
    }

    [TestMethod]
    public void OneItemUnderTheCornerIsSwappedWhateverItsSize()
    {
        Landing<string> landing = GridLanding.Find(Grid, [At("pack", 2, 0, 2, 2)], "ring", new(1, 1), new(3, 1));

        Assert.AreEqual(LandingKind.Swap, landing.Kind);
        Assert.AreEqual("pack", landing.Covered);
    }

    [TestMethod]
    public void TwoItemsRefuseTheLanding()
    {
        Landing<string> landing = GridLanding.Find(Grid, [At("ring", 1, 0), At("potion", 2, 1)], "sword", new(2, 2), new(1, 0));

        Assert.AreEqual(LandingKind.CoversSeveral, landing.Kind);
        Assert.IsFalse(landing.IsPossible);
    }

    [TestMethod]
    public void ItemDoesNotBlockItself()
    {
        Landing<string> landing = GridLanding.Find(Grid, [At("sword", 0, 0, 1, 2)], "sword", new(1, 2), new(0, 1));

        Assert.AreEqual(LandingKind.Free, landing.Kind);
    }

    [TestMethod]
    public void PlaceThatSticksOutIsOutside()
    {
        Landing<string> landing = GridLanding.Find(Grid, [], "sword", new(1, 2), new(0, 2));

        Assert.AreEqual(LandingKind.Outside, landing.Kind);
    }

    [TestMethod]
    public void NearestUsesTheCornerOfTheDrawnItemAndStaysInTheGrid()
    {
        Assert.AreEqual(new GridCell(1, 1), GridLanding.Nearest(Grid, new(1, 2), 40, 44, 34));
        Assert.AreEqual(new GridCell(4, 1), GridLanding.Nearest(Grid, new(1, 2), 900, 700, 34));
        Assert.AreEqual(new GridCell(0, 0), GridLanding.Nearest(Grid, new(1, 1), -50, -50, 34));
    }

    [TestMethod]
    public void AnItemLandsOnThePageThatIsDrawnAndNotAcrossTwo()
    {
        ItemGrid pages = new(5, 6, rowsPerPage: 3);

        Assert.AreEqual(LandingKind.Outside, GridLanding.Find<string>(pages, [], "sword", new(1, 2), new(0, 2)).Kind);
        Assert.AreEqual(new GridCell(1, 1), GridLanding.Nearest(pages, new(1, 2), 40, 700, 34));
        Assert.AreEqual(new GridCell(1, 3), GridLanding.Nearest(pages, new(1, 2), 40, -10, 34, page: 1));
    }

    [TestMethod]
    public void FindPlacesListsFreeCellsAndSwaps()
    {
        List<GridCell> found = [];

        GridLanding.FindPlaces(new GridSize(2, 2), [At("ring", 0, 0), At("potion", 1, 0)], "sword", new(1, 2), found);

        CollectionAssert.AreEqual(new[] { new GridCell(0, 0), new GridCell(1, 0) }, found);
    }
}
