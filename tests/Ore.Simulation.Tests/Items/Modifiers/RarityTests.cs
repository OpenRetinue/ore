// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items.Modifiers;

namespace Ore.Simulation.Tests.Items.Modifiers;

[TestClass]
public sealed class RarityTests
{
    private const int Draws = 2_000;

    private static readonly ItemRarity Common = new(new DefinitionId("common"), 0) { Weight = 9 };
    private static readonly ItemRarity Rare = new(new DefinitionId("rare"), 1) { Weight = 1, LeastItemLevel = 10 };
    private static readonly ItemRarity Epic = new(new DefinitionId("epic"), 2) { Weight = 1, LeastItemLevel = 20 };
    private static readonly ItemRarity[] All = [Common, Rare, Epic];

    private readonly RandomNumbers _random = new(1);

    [TestMethod]
    public void ARarityThatTheLevelDoesNotAllowGivesWayToTheNextLowerOrToItsElse()
    {
        Assert.AreSame(Rare, RarityChoice.ForLevel(All, Epic, 15, _random));
        Assert.AreSame(Common, RarityChoice.ForLevel(All, Epic, 5, _random));
        Assert.AreSame(Epic, RarityChoice.ForLevel(All, Epic, 20, _random));
        Assert.IsNull(RarityChoice.ForLevel([Rare, Epic], Epic, 5, _random));
        ItemRarity set = Epic with { Else = new RarityElse { Rarity = Common.Id } };
        Assert.AreSame(Common, RarityChoice.ForLevel([Common, Rare, set], set, 15, _random));
    }

    [TestMethod]
    public void RaritiesThatAreDrawnInPlaceOfEachOtherAreEachTriedOnce()
    {
        ItemRarity[] all = [Common with { Else = new RarityElse { Drawn = true } }, Rare with { Else = new RarityElse { Drawn = true } }];

        Assert.AreSequenceEqual([all[1], all[0]], RarityChoice.InOrder(all, all[1], 15, _random));
    }

    [TestMethod]
    public void ADrawGivesOnlyWhatTheLevelAllows()
    {
        int rare = 0;
        for (int draw = 0; draw < Draws; draw++)
        {
            ItemRarity? rarity = RarityChoice.Draw(All, 15, _random);
            Assert.AreNotSame(Epic, rarity);
            rare += rarity == Rare ? 1 : 0;
        }
        Assert.AreEqual(Draws / 10, rare, Draws / 25);
    }

    [TestMethod]
    public void LuckMakesModifiersLikelierAndLevelZeroHasNone()
    {
        ItemRarity rarity = Common with { Counts = [new ModifierCount(0, 3), new ModifierCount(1, 1)], LuckScale = 0.01 };
        Assert.AreEqual(0, rarity.DrawCount(0, 0, _random));
        int plain = 0;
        int lucky = 0;
        for (int draw = 0; draw < Draws; draw++)
        {
            plain += rarity.DrawCount(5, 0, _random);
            lucky += rarity.DrawCount(5, 200, _random);
        }
        Assert.AreEqual(Draws / 4, plain, Draws / 25);
        Assert.AreEqual(Draws / 2, lucky, Draws / 25);
    }
}
