// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Frozen;
using Ore.Content;
using Ore.Simulation.Items.Modifiers;

namespace Ore.Simulation.Tests.Items.Modifiers;

[TestClass]
public sealed class ModifierPickerTests
{
    private static readonly DefinitionId Rare = new("rare");
    private static readonly FrozenSet<DefinitionId> Sword = Ids("sword", "melee");

    private readonly RandomNumbers _random = new(1);
    private readonly List<PickedModifier> _picked = [];

    private static ItemModifier<string> Prefix(string id) => new(new DefinitionId(id), ModifierSlot.Prefix);

    private static ItemModifier<string> Suffix(string id) => new(new DefinitionId(id), ModifierSlot.Suffix);

    private static FrozenSet<DefinitionId> Ids(params string[] ids) => ids.Select(static id => new DefinitionId(id)).ToFrozenSet();

    private static IEnumerable<PickedModifier> Fixed(params string[] ids) =>
        ids.Select(static id => new PickedModifier(new DefinitionId(id), new Dictionary<string, float>()));

    private static ModifierRequest Request(int count, int level = 10, int prefixes = 2, int suffixes = 2) =>
        new(Sword, Rare, level, count, prefixes, suffixes);

    private string Listed() => string.Join(" ", _picked.Select(static one => one.Modifier.Value).Order(StringComparer.Ordinal));

    private int Pick(ModifierCatalog<string> catalog, ModifierRequest request) =>
        new ModifierPicker<string>(catalog).Pick(request, _random, _picked);

    [TestMethod]
    public void OnlyModifiersThatFitTheItemItsLevelAndRarityArePicked()
    {
        ModifierCatalog<string> catalog = new(
        [
            Prefix("sharp") with { Fits = [[new("sword"), new("axe")], [new("melee")]] },
            Prefix("for_bows") with { Fits = [[new("bow")]] },
            Prefix("sword_but_ranged") with { Fits = [[new("sword")], [new("ranged")]] },
            Suffix("high") with { Levels = new LevelRange(20, 40) },
            Suffix("common_only") with { Rarities = [new("common")] },
            Suffix("of_rare") with { Rarities = [new("rare")] },
        ]);

        Assert.AreEqual(2, Pick(catalog, Request(6)));
        Assert.AreEqual("of_rare sharp", Listed());
    }

    [TestMethod]
    public void FamiliesNeverMeetAndExcludesWorkBothWays()
    {
        ModifierCatalog<string> catalog = new(
        [
            Prefix("strong") with { Family = "life" },
            Suffix("of_life") with { Family = "life" },
            Prefix("fiery") with { Family = "fire", Excludes = ["frost"] },
            Suffix("of_frost") with { Family = "frost" },
        ]);

        for (int item = 0; item < 200; item++)
        {
            _picked.Clear();
            Pick(catalog, Request(4));
            string listed = Listed();
            Assert.IsFalse(listed.Contains("strong", StringComparison.Ordinal) && listed.Contains("of_life", StringComparison.Ordinal), listed);
            Assert.IsFalse(listed.Contains("fiery", StringComparison.Ordinal) && listed.Contains("of_frost", StringComparison.Ordinal), listed);
            Assert.AreEqual(2, _picked.Count, listed);
        }
    }

    [TestMethod]
    public void SlotsHaveRoomForTheirMostAndEachNameComesOnce()
    {
        ModifierCatalog<string> catalog = new([Prefix("a"), Prefix("b"), Suffix("c"), Suffix("d")]);

        Assert.AreEqual(2, Pick(catalog, Request(4, prefixes: 1, suffixes: 1)));
        Assert.AreEqual(1, _picked.Count(static one => one.Modifier.Value is "a" or "b"));

        _picked.Clear();
        Assert.AreEqual(4, Pick(catalog, Request(9)));
        Assert.AreEqual("a b c d", Listed());
    }

    [TestMethod]
    public void TheSlotThatComesFirstIsFilledUpBeforeTheOther()
    {
        ModifierCatalog<string> catalog = new([Prefix("a"), Suffix("b"), Suffix("c"), Prefix("d")]);

        for (int item = 0; item < 50; item++)
        {
            _picked.Clear();
            Assert.AreEqual(3, Pick(catalog, Request(3) with { FillsFirst = ModifierSlot.Suffix }));
            Assert.IsTrue(_picked[0].Modifier.Value is "b" or "c" && _picked[1].Modifier.Value is "b" or "c", Listed());
        }
    }

    [TestMethod]
    public void AFixedModifierCountsForFamiliesAndOneGoneFromTheContentIsPassedOver()
    {
        ModifierCatalog<string> catalog = new([Prefix("strong") with { Family = "life" }, Suffix("of_life") with { Family = "life" }, Suffix("swift")]);
        _picked.Add(new PickedModifier(new DefinitionId("strong"), new Dictionary<string, float>()));
        _picked.Add(new PickedModifier(new DefinitionId("removed_long_ago"), new Dictionary<string, float>()));

        Assert.AreEqual(1, Pick(catalog, Request(3)));
        Assert.AreEqual("removed_long_ago strong swift", Listed());
    }

    [TestMethod]
    public void PicksFollowWeightsAndWeightZeroIsNeverPicked()
    {
        ModifierCatalog<string> catalog = new([Prefix("often") with { Weight = 3 }, Prefix("seldom"), Prefix("never") with { Weight = 0 }]);
        int often = 0;
        for (int item = 0; item < 2000; item++)
        {
            _picked.Clear();
            Pick(catalog, Request(1));
            Assert.AreNotEqual("never", _picked[0].Modifier.Value);
            often += _picked[0].Modifier.Value == "often" ? 1 : 0;
        }
        Assert.AreEqual(1500, often, 75);
        _picked.Clear();
        Assert.AreEqual(0, Pick(new ModifierCatalog<string>([Prefix("named_only") with { Weight = 0 }]), Request(1)));
    }

    [TestMethod]
    public void RollsAreKeptWithinTheirRanges()
    {
        ModifierCatalog<string> catalog = new(
        [
            Prefix("strong") with
            {
                Rolls = new Dictionary<string, ModifierRoll> { ["amount"] = new(10, 12, Whole: true), ["share"] = new(0.5f, 0.75f) },
            },
        ]);
        HashSet<float> amounts = [];
        for (int item = 0; item < 300; item++)
        {
            _picked.Clear();
            Pick(catalog, Request(1));
            amounts.Add(_picked[0].Values["amount"]);
            Assert.IsTrue(_picked[0].Values["share"] is >= 0.5f and <= 0.75f);
        }
        Assert.AreEqual("10 11 12", string.Join(" ", amounts.Order()));
    }
}
