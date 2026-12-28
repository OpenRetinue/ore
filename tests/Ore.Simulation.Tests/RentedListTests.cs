// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Tests;

[TestClass]
public sealed class RentedListTests
{
    [TestMethod]
    public void DisposingTwiceOrADefaultGivesNoListOutTwice()
    {
        default(RentedList<EntityId>).Dispose();
        RentedList<EntityId> rented = new();
        rented.Dispose();
        rented.Dispose();
        using RentedList<EntityId> first = new();
        using RentedList<EntityId> second = new();
        Assert.AreNotSame(first.List, second.List);
    }
}
