// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore;

/// <summary>What a piece of work allocates on the test's thread.</summary>
/// <remarks>Measured from a freshly collected heap, as BenchmarkDotNet does: without the collection, one step in a few full runs
/// counted a few kilobytes at a random step. <see cref="WhenWarm"/> also runs the work many times after the collection, so that
/// tiered compilation and first use fall outside the measure, and the first call after a collection, which allocated a few
/// hundred bytes once, does too. A test that measures this way is not parallelized, since a collection that another test causes
/// moves the count of the thread.</remarks>
internal static class Allocations
{
    private const int WarmUps = 200;

    public static long During(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        Settle();
        long before = GC.GetAllocatedBytesForCurrentThread();
        work();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    public static long WhenWarm(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        Settle();
        for (int run = 0; run < WarmUps; run++)
        {
            work();
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        work();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    public static void Settle()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }
}
