// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;

namespace Ore.Characters.Tests.Equipment;

[TestClass]
public sealed class WieldingTests
{
    private const int MainSlot = 0;
    private const int OffSlot = 1;
    private const int Sword = 1;
    private const int Dagger = 2;
    private const int Shield = 3;
    private const int GreatAxe = 4;
    private const int Bow = 5;

    private const int Blade = 0;
    private const int Guard = 1;
    private const int TwoHanded = 2;
    private const int Ranged = 3;

    private const int Unarmed = 10;
    private const int OneWeapon = 11;
    private const int TwoWeapons = 12;
    private const int WeaponAndShield = 13;
    private const int ShieldOnly = 14;
    private const int BothHands = 15;
    private const int Archer = 16;

    private static readonly SlotSet Main = SlotSet.Of(MainSlot);
    private static readonly SlotSet Off = SlotSet.Of(OffSlot);
    private static readonly SlotSet Both = SlotSet.Of(MainSlot, OffSlot);

    private static readonly StanceTable Stances = new(
        [
            new(StanceRule.Empty, Guard, ShieldOnly),
            new(StanceRule.Any, Guard, WeaponAndShield),
            new(Ranged, StanceRule.Any, Archer),
            new(TwoHanded, StanceRule.Empty, BothHands),
            new(Blade, Blade, TwoWeapons),
            new(Blade, StanceRule.Empty, OneWeapon),
            new(StanceRule.Empty, Blade, OneWeapon),
        ],
        Unarmed);

    [TestMethod]
    public void PreferredHandComesFirstAndTheRestKeepTheirOrder()
    {
        SlotSet[] ordered = new SlotSet[2];

        Wielding.PreferSlots([Main, Off], Off, ordered);
        Assert.AreSequenceEqual(new[] { Off, Main }, ordered);

        Wielding.PreferSlots([Main, Off], default, ordered);
        Assert.AreSequenceEqual(new[] { Main, Off }, ordered);
    }

    [TestMethod]
    public void WayThatNeedsMoreThanThePreferredHandIsNotPreferred()
    {
        SlotSet[] ordered = new SlotSet[2];

        Wielding.PreferSlots([Off, Both], Main, ordered);

        Assert.AreSequenceEqual(new[] { Off, Both }, ordered);
    }

    [TestMethod]
    public void ChosenHandActsBeforeTheOthers()
    {
        WornItem[] worn = [new(Sword, Main), new(Dagger, Off)];

        Assert.AreEqual(1, Wielding.FindActive(worn, [OffSlot, MainSlot], null, 0, new IsBlade()));
        Assert.AreEqual(0, Wielding.FindActive(worn, [MainSlot, OffSlot], null, 0, new IsBlade()));
    }

    [TestMethod]
    public void HandThatFailsTheTestIsPassedOver()
    {
        WornItem[] worn = [new(Sword, Main), new(Shield, Off)];

        Assert.AreEqual(0, Wielding.FindActive(worn, [OffSlot, MainSlot], null, 0, new IsBlade()));
        Assert.AreEqual(-1, Wielding.FindActive([new(Shield, Off)], [OffSlot, MainSlot], null, 0, new IsBlade()));
    }

    [TestMethod]
    public void ItemOfASetNotChosenNeitherActsNorGivesAStance()
    {
        WeaponSets sets = new([Both, SlotSet.Of(2, 3)]);
        WornItem[] worn = [new(Bow, SlotSet.Of(2, 3)), new(Sword, Main)];

        Assert.AreEqual(1, Wielding.FindActive(worn, [2, MainSlot], sets, 0, new IsAny()));
        Assert.AreEqual(Unarmed, Stances.Find(worn, [2, 3], sets, 0, new Grips()));
        Assert.AreEqual(Archer, Stances.Find(worn, [2, 3], sets, 1, new Grips()));
    }

    [TestMethod]
    public void StanceFollowsWhatTheHandsHold()
    {
        Assert.AreEqual(Unarmed, Stances.Find([], [MainSlot, OffSlot], null, 0, new Grips()));
        Assert.AreEqual(OneWeapon, Stances.Find([new(Sword, Main)], [MainSlot, OffSlot], null, 0, new Grips()));
        Assert.AreEqual(TwoWeapons, Stances.Find([new(Sword, Main), new(Dagger, Off)], [MainSlot, OffSlot], null, 0, new Grips()));
        Assert.AreEqual(WeaponAndShield, Stances.Find([new(Sword, Main), new(Shield, Off)], [MainSlot, OffSlot], null, 0, new Grips()));
        Assert.AreEqual(ShieldOnly, Stances.Find([new(Shield, Off)], [MainSlot, OffSlot], null, 0, new Grips()));
    }

    [TestMethod]
    public void ItemInBothHandsCountsOnceInTheMainHand()
    {
        Assert.AreEqual(BothHands, Stances.Find([new(GreatAxe, Both)], [MainSlot, OffSlot], null, 0, new Grips()));
    }

    [TestMethod]
    public void ARuleForTheOffHandHoldsForEachOfSeveral()
    {
        int[] four = [MainSlot, OffSlot, 2, 3];
        WornItem[] worn = [new(Sword, Main), new(Dagger, Off), new(Sword, SlotSet.Of(2)), new(Dagger, SlotSet.Of(3))];

        Assert.AreEqual(TwoWeapons, Stances.Find(worn, four, null, 0, new Grips()));
        Assert.AreEqual(Unarmed, Stances.Find(worn.AsSpan(0, 3), four, null, 0, new Grips()));
        Assert.AreEqual(WeaponAndShield, Stances.Find([new(Sword, Main), new(Shield, SlotSet.Of(OffSlot, 2, 3))], four, null, 0, new Grips()));
    }

    [TestMethod]
    public void FirstMatchingRuleWinsAndNoneGivesTheFallback()
    {
        Assert.AreEqual(WeaponAndShield, Stances.Find(Ranged, Guard));
        Assert.AreEqual(Unarmed, Stances.Find(TwoHanded, Blade));
    }

    [TestMethod]
    public void RuleWithAnUnknownGripIsRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new StanceTable([new(-3, StanceRule.Any, OneWeapon)], Unarmed));
    }

    [TestMethod]
    public void WhoHasOneHandHoldsNothingInAnother() => Assert.AreEqual(OneWeapon, Stances.Find(Blade));

    [TestMethod]
    public void TableWithoutRulesGivesTheFallback() => Assert.AreEqual(Unarmed, new StanceTable(default, Unarmed).Find(0, 0));

    private readonly struct IsBlade : IItemTest
    {
        public bool Passes(int item) => item is Sword or Dagger;
    }

    private readonly struct IsAny : IItemTest
    {
        public bool Passes(int item) => true;
    }

    private readonly struct Grips : IItemGrips
    {
        public int GetGrip(int item) => item switch
        {
            Sword or Dagger => Blade,
            Shield => Guard,
            GreatAxe => TwoHanded,
            Bow => Ranged,
            _ => throw new ArgumentOutOfRangeException(nameof(item)),
        };
    }
}
