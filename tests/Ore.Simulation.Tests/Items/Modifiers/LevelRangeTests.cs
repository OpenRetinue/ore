// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Items.Modifiers;

namespace Ore.Simulation.Tests.Items.Modifiers;

[TestClass]
public sealed class LevelRangeTests
{
    [TestMethod]
    public void ADrawStaysInItsRange()
    {
        RandomNumbers random = new(1);
        LevelRange range = new(3, 5);
        HashSet<int> seen = [];
        for (int draw = 0; draw < 200; draw++)
        {
            seen.Add(range.Draw(random));
        }
        Assert.AreEqual("3 4 5", string.Join(" ", seen.Order()));
    }
}
