// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Characters.Inventories;

namespace Ore.Characters.Tests.Equipment;

[TestClass]
public sealed class EquipmentChangeTests
{
    private const int Sword = 1;
    private const int Shield = 2;
    private const int Bow = 3;
    private const int Helmet = 4;

    private static readonly SlotSet Main = SlotSet.Of(0);
    private static readonly SlotSet Off = SlotSet.Of(1);
    private static readonly SlotSet BothHands = SlotSet.Of(0, 1);
    private static readonly SlotSet Head = SlotSet.Of(2);

    private static readonly WornItem[] Worn = [new(Sword, Main), new(Shield, Off), new(Helmet, Head)];

    [TestMethod]
    public void ItemForBothHandsTakesOffWhatIsInEither()
    {
        (WornItem[] after, int[] off, int[] on) = Change(Worn, new WornItem(Bow, BothHands));

        CollectionAssert.AreEqual(new WornItem[] { new(Helmet, Head), new(Bow, BothHands) }, after);
        CollectionAssert.AreEqual(new[] { Sword, Shield }, off);
        CollectionAssert.AreEqual(new[] { Bow }, on);
    }

    [TestMethod]
    public void ItemForOneHandTakesOffTheOneThatNeedsBoth()
    {
        (WornItem[] after, int[] off, _) = Change([new(Bow, BothHands)], new WornItem(Shield, Off));

        CollectionAssert.AreEqual(new WornItem[] { new(Shield, Off) }, after);
        CollectionAssert.AreEqual(new[] { Bow }, off);
    }

    [TestMethod]
    public void SeveralItemsChangeAtOnce()
    {
        (WornItem[] after, int[] off, int[] on) = Change(
            [new(Bow, BothHands), new(Helmet, Head)], new(Sword, Main), new(Shield, Off), new(Helmet, default));

        CollectionAssert.AreEqual(new WornItem[] { new(Sword, Main), new(Shield, Off) }, after);
        CollectionAssert.AreEqual(new[] { Bow, Helmet }, off);
        CollectionAssert.AreEqual(new[] { Sword, Shield }, on);
    }

    [TestMethod]
    public void ItemThatChangesItsSlotsIsNeitherPutOnNorTakenOff()
    {
        (WornItem[] after, int[] off, int[] on) = Change([new(Sword, Main)], new WornItem(Sword, Off));

        CollectionAssert.AreEqual(new WornItem[] { new(Sword, Off) }, after);
        Assert.IsEmpty(off);
        Assert.IsEmpty(on);
    }

    [TestMethod]
    public void WantedItemsMayNotShareASlot()
    {
        WornItem[] after = new WornItem[8];

        Assert.ThrowsExactly<ArgumentException>(
            () => EquipmentChange.Plan([], [new(Bow, BothHands), new(Shield, Off)], after));
        Assert.ThrowsExactly<ArgumentException>(
            () => EquipmentChange.Plan([], [new(Sword, Main), new(Sword, Off)], after));
    }

    [TestMethod]
    public void FreeSlotsAreFoundInTheOrderOfPreference()
    {
        SlotSet[] fits = [Main, Off];

        Assert.IsTrue(EquipmentChange.TryFindFree([new(Sword, Main)], Shield, fits, out SlotSet slots));
        Assert.AreEqual(Off, slots);
        Assert.IsTrue(EquipmentChange.TryFindFree([], Shield, fits, out slots));
        Assert.AreEqual(Main, slots);
        Assert.IsFalse(EquipmentChange.TryFindFree(Worn, Bow, fits, out _));
        Assert.IsFalse(EquipmentChange.TryFindFree([], Bow, [], out _));
    }

    [TestMethod]
    public void FewestItemsComeOff()
    {
        Assert.IsTrue(EquipmentChange.TryFindFewest(Worn, Bow, [BothHands, Head], out SlotSet slots, out int comesOff));
        Assert.AreEqual((Head, 1), (slots, comesOff));

        // Both are taken, so the preferred one is.
        Assert.IsTrue(EquipmentChange.TryFindFewest(Worn, Bow, [Off, Main], out slots, out comesOff));
        Assert.AreEqual((Off, 1), (slots, comesOff));

        // Its own slot is not in its way.
        Assert.IsTrue(EquipmentChange.TryFindFewest(Worn, Sword, [Off, Main], out slots, out comesOff));
        Assert.AreEqual((Main, 0), (slots, comesOff));
    }

    // The bow leaves two cells, and the sword and the shield need three. The sword alone would fit.
    [TestMethod]
    [DataRow(2, 1, false)]
    [DataRow(3, 1, true)]
    public void ChangeHasRoomOnlyWhenEverythingThatComesOffHasIt(int width, int height, bool hasRoom)
    {
        Dictionary<int, GridSize> sizes = new() { [Sword] = new(2, 1), [Shield] = new(1, 1), [Bow] = new(2, 1) };
        Dictionary<int, GridArea> bag = new() { [Bow] = new(0, 0, sizes[Bow]) };

        (_, int[] off, int[] on) = Change(Worn, new WornItem(Bow, BothHands));
        List<GridArea> filled = [.. bag.Where(entry => !on.Contains(entry.Key)).Select(entry => entry.Value)];
        bool allFit = true;
        foreach (int item in off)
        {
            allFit &= GridPlacement.TryFindPlace(
                new(width, height), filled.ToArray(), sizes[item], GridScan.RowByRow, out GridArea place);
            filled.Add(place);
        }

        Assert.AreEqual(hasRoom, allFit);
    }

    private static (WornItem[] After, int[] Off, int[] On) Change(WornItem[] worn, params WornItem[] wanted)
    {
        WornItem[] after = new WornItem[worn.Length + wanted.Length];
        after = after[..EquipmentChange.Plan(worn, wanted, after)];
        int[] off = new int[worn.Length];
        int[] on = new int[after.Length];
        return (after, off[..EquipmentChange.FindOnlyInFirst(worn, after, off)],
            on[..EquipmentChange.FindOnlyInFirst(after, worn, on)]);
    }
}
