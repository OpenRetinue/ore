// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.State;

[TestClass]
public sealed class EntityTableTests
{
    [TestMethod]
    public void IdentifierIsNotIssuedAgainAfterALoad()
    {
        EntityTable table = new();
        EntityId kept = table.Add();
        EntityId removed = table.Add();
        table.Remove(removed);

        EntityTable loaded = new(table.LastSerial, [kept]);
        EntityId next = loaded.Add();

        Assert.IsTrue(loaded.Contains(kept));
        Assert.AreEqual(removed.Slot, next.Slot);
        Assert.AreNotEqual(removed, next);
        Assert.IsFalse(loaded.Contains(removed));
    }

    [TestMethod]
    public void ALoadedTableIssuesWhatTheSavedOneWould()
    {
        EntityTable table = new();
        EntityId[] all = [table.Add(), table.Add(), table.Add(), table.Add()];
        table.Remove(all[2]);
        table.Remove(all[1]);

        EntityTable loaded = new(table.LastSerial, [all[0], all[3]]);

        Assert.AreEqual(table.Add(), loaded.Add());
    }

    // Slots and serials grow together, so a hash that combines them would be the same for most entities.
    [TestMethod]
    public void IdentifiersHaveDifferentHashCodes()
    {
        EntityTable table = new();

        int[] hashCodes = [.. Enumerable.Range(0, 1000).Select(_ => table.Add().GetHashCode())];

        Assert.AreEqual(1000, hashCodes.Distinct().Count());
    }

    [TestMethod]
    public void RunningOutOfIdentifiersIsAnErrorThatChangesNothing()
    {
        EntityTable table = new(uint.MaxValue, []);

        Assert.ThrowsExactly<InvalidOperationException>(() => table.Add());
        Assert.AreEqual(0, table.Count);
    }

    [TestMethod]
    [DataRow(0, 0u, DisplayName = "No serial")]
    [DataRow(0, 4u, DisplayName = "Above the counter")]
    [DataRow(-1, 1u, DisplayName = "No such slot")]
    [DataRow(5, 2u, DisplayName = "Slot taken")]
    [DataRow(int.MaxValue, 2u, DisplayName = "Slot above the serial")]
    public void ContradictoryIdentifierIsRefusedOnLoad(int slot, uint serial) =>
        Assert.ThrowsExactly<InvalidDataException>(() => new EntityTable(3, [new EntityId(5, 1), new EntityId(slot, serial)]));

    [TestMethod]
    public void RememberedIdentifierSurvivesJson()
    {
        WeakId remembered = new(new EntityId(7, uint.MaxValue));

        Assert.AreEqual(remembered, JsonSerializer.Deserialize<WeakId>(JsonSerializer.Serialize(remembered)));
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<WeakId>("-1"));
    }
}
