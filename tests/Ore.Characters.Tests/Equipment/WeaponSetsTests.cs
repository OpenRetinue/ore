// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;

namespace Ore.Characters.Tests.Equipment;

[TestClass]
public sealed class WeaponSetsTests
{
    private static readonly SlotSet First = SlotSet.Of(0, 1);
    private static readonly SlotSet Second = SlotSet.Of(2, 3);

    [TestMethod]
    public void OnlyTheChosenSetIsInUse()
    {
        WeaponSets sets = new([First, Second]);

        Assert.IsTrue(sets.IsInUse(SlotSet.Of(1), chosen: 0));
        Assert.IsFalse(sets.IsInUse(SlotSet.Of(1), chosen: 1));
        Assert.IsTrue(sets.IsInUse(SlotSet.Of(2, 3), chosen: 1));
        Assert.IsTrue(sets.IsInUse(SlotSet.Of(7), chosen: 0), "a slot outside all sets");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => sets.IsInUse(First, chosen: 2));
    }

    [TestMethod]
    public void SetsHaveSlotsOfTheirOwn()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new WeaponSets([First, SlotSet.Of(1, 2)]));
        Assert.ThrowsExactly<ArgumentException>(() => new WeaponSets([First, default]));
        Assert.ThrowsExactly<ArgumentException>(() => new WeaponSets([]));
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(64)]
    public void SlotsAreNumberedUpTo63(int slot)
    {
        Assert.IsTrue(SlotSet.Of(0, 63).Contains(63));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SlotSet.Of(slot));
    }
}
