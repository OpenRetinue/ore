// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Regions;

namespace Ore.Simulation.Tests.Regions;

/// <summary>Entries by their names, against a table that is sorted anew each time.</summary>
[TestClass]
public sealed class NamedEntriesTests
{
    private readonly record struct Entry(DefinitionId Name, int Value);

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void TheListIsAlwaysAsIfItWereSortedAnew(int seed)
    {
        Random random = new(seed);
        NamedEntries<Entry> entries = new(static entry => entry.Name);
        Dictionary<DefinitionId, Entry> expected = [];
        for (int turn = 0; turn < 2000; turn++)
        {
            Entry entry = Draw(turn);
            Assert.AreEqual(expected.TryAdd(entry.Name, entry), entries.Add(entry));
            DefinitionId removed = Draw(turn).Name;
            Assert.AreEqual(expected.Remove(removed), entries.Remove(removed));
            AssertSame(Sort(expected), entries.Ordered.ToArray());
            Assert.AreEqual(expected.TryGetValue(entry.Name, out Entry one), entries.TryGet(entry.Name, out Entry other));
            Assert.AreEqual(one, other);

            // What is added has no entry, or its entry is left out.
            List<DefinitionId> without = [.. Enumerable.Range(0, random.Next(6)).Select(_ => Draw(turn).Name)];
            List<Entry> with = [.. Enumerable.Range(0, random.Next(6)).Select(_ => Draw(-turn)).DistinctBy(static one => one.Name)];
            without.AddRange(with.Select(static one => one.Name));
            Dictionary<DefinitionId, Entry> changed = new(expected);
            without.ForEach(name => changed.Remove(name));
            with.ForEach(one => changed.Add(one.Name, one));
            AssertSame(Sort(changed), entries.CopyWith(without, with));
            AssertSame(Sort(expected), entries.Ordered.ToArray());
        }

        // Few enough to meet again, in two cases that are the same id and are in different places of the order.
        Entry Draw(int value) => new(new(random.Next(2) == 0 ? $"thing_{random.Next(40)}" : $"Thing_{random.Next(40)}"), value);

        static Entry[] Sort(Dictionary<DefinitionId, Entry> entries) => [.. entries.Values.OrderBy(static entry => entry.Name.Value, StringComparer.Ordinal)];

        // Two ids are the same in any case, but a save has them as they are written.
        static void AssertSame(IEnumerable<Entry> expected, IEnumerable<Entry> found) =>
            Assert.AreSequenceEqual(expected.Select(static entry => (entry.Name.Value, entry.Value)), found.Select(static entry => (entry.Name.Value, entry.Value)));
    }
}
