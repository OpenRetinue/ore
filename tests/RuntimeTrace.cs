// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Runtime;

namespace Ore;

/// <summary>What the runtime did in each of some measured steps, to say it when a step has allocated and should not have.</summary>
/// <remarks>All of its memory is made before the first step, and it reads only what allocates nothing itself.</remarks>
internal sealed class RuntimeTrace
{
    private readonly Reading[] _before;
    private readonly Reading[] _after;

    public RuntimeTrace(int steps)
    {
        (_before, _after) = (new Reading[steps], new Reading[steps]);
        // Its own methods are compiled here and not in the first steps.
        for (int step = 0; step < steps; step++)
        {
            Begin(step);
            End(step);
        }
    }

    public void Begin(int step) => _before[step] = Reading.Now();

    public void End(int step) => _after[step] = Reading.Now();

    /// <summary>Says in which steps this thread allocated, and what the runtime did then.</summary>
    public string DescribeAllocations()
    {
        int[] steps = [.. Enumerable.Range(0, _after.Length).Where(step => _after[step].Bytes != _before[step].Bytes)];
        return string.Join("\n", [steps.Length == 0 ? "No byte came in a step, but between them." : "Bytes came", .. steps.Select(Describe), DescribeMemory()]);
    }

    public string Describe(int step)
    {
        (Reading before, Reading after) = (_before[step], _after[step]);
        return string.Create(CultureInfo.InvariantCulture, $"in step {step}: {after.Bytes - before.Bytes} bytes on this thread, while all threads together took {after.BytesOfAll - before.BytesOfAll} in blocks of some kilobytes, {after.Methods - before.Methods} methods compiled on this thread and {after.MethodsOfAll - before.MethodsOfAll} on all, after {before.MethodsOfAll}, {after.Collections0 - before.Collections0}/{after.Collections1 - before.Collections1}/{after.Collections2 - before.Collections2} collections of generation 0/1/2, after {before.Collections0}/{before.Collections1}/{before.Collections2}, paused {(after.Paused - before.Paused).TotalMilliseconds:0.###} ms");
    }

    /// <summary>Says how full the memory was at the last collection. The runtime allocates to tell it, so it is not for a measured step.</summary>
    public static string DescribeMemory()
    {
        GCMemoryInfo last = GC.GetGCMemoryInfo(GCKind.Any);
        return string.Create(CultureInfo.InvariantCulture, $"Memory at the last collection, number {last.Index} of generation {last.Generation}: {ToMegabytes(last.MemoryLoadBytes)} of {ToMegabytes(last.TotalAvailableMemoryBytes)} MB in use on the machine, high from {ToMegabytes(last.HighMemoryLoadThresholdBytes)}, heap {ToMegabytes(last.HeapSizeBytes)} MB");
    }

    private static long ToMegabytes(long bytes) => bytes / (1024 * 1024);

    private readonly record struct Reading(
        long Bytes, long BytesOfAll, long Methods, long MethodsOfAll, int Collections0, int Collections1, int Collections2, TimeSpan Paused)
    {
        public static Reading Now() => new(
            GC.GetAllocatedBytesForCurrentThread(),
            GC.GetTotalAllocatedBytes(),
            JitInfo.GetCompiledMethodCount(currentThread: true),
            JitInfo.GetCompiledMethodCount(),
            GC.CollectionCount(0),
            GC.CollectionCount(1),
            GC.CollectionCount(2),
            GC.GetTotalPauseDuration());
    }
}
