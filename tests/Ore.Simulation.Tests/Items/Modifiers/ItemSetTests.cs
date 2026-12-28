// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items.Modifiers;

namespace Ore.Simulation.Tests.Items.Modifiers;

[TestClass]
public sealed class ItemSetTests
{
    private static readonly DefinitionId Wolf = new("wolf_set");

    [TestMethod]
    public void TheBonusIsThatOfTheHighestNumberDeclaredUpToThePiecesWorn()
    {
        ItemSet<string> set = new(Wolf) { Bonuses = new Dictionary<int, string> { [2] = "two", [4] = "four" } };

        Assert.IsFalse(set.TryGetBonus(1, out _));
        Assert.IsTrue(set.TryGetBonus(3, out string? bonus));
        Assert.AreEqual("two", bonus);
        Assert.IsTrue(set.TryGetBonus(5, out bonus));
        Assert.AreEqual("four", bonus);
    }
}
