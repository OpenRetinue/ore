// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.State;

[TestClass]
public sealed class ListPoolTests
{
    [TestMethod]
    public void ListsKeepTheirPlaceAndTheirEntriesWhileThePoolGrows()
    {
        ListPool<int> pool = new();
        int[] lengths = [3, 64, 1, 200, 40, 40, 65, 0, 7];
        ListBlock[] blocks = new ListBlock[lengths.Length];
        ref ListEntry<int> first = ref Unsafe.NullRef<ListEntry<int>>();
        for (int index = 0; index < lengths.Length; index++)
        {
            blocks[index] = pool.Rent(lengths[index]);
            pool.EntriesOf(blocks[index]).Fill(new ListEntry<int>(1, index));
            if (index == 0)
            {
                first = ref pool.EntriesOf(blocks[0])[0];
            }
        }

        Assert.IsTrue(Unsafe.AreSame(ref first, ref pool.EntriesOf(blocks[0])[0]));
        for (int index = 0; index < lengths.Length; index++)
        {
            Assert.AreEqual(lengths[index], pool.EntriesOf(blocks[index]).Length);
            foreach (ListEntry<int> entry in pool.EntriesOf(blocks[index]))
            {
                Assert.AreEqual(index, entry.Value);
            }
        }
    }
}
