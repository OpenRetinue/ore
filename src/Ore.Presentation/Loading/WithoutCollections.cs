// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime;

namespace Ore.Presentation.Loading;

/// <summary>Holds the garbage collector off while a game loads, so that a load takes less time and a loading screen does not hitch.</summary>
public static class WithoutCollections
{
    /// <summary>Runs a load without a collection, for all threads of the process, until the load has returned or thrown. If all threads together make more than
    /// <paramref name="bytes"/> meanwhile, or somebody holds the collector off already, it collects as it does without this.</summary>
    /// <param name="bytes">How much memory to have ready for what is made meanwhile, or 0 to leave the collector as it is.</param>
    /// <param name="load">The load, such as the call of <c>GameSetup.TryBuild</c>.</param>
    /// <returns>What the load gives.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The number is negative, or more than the collector can hold.</exception>
    public static T Run<T>(long bytes, Func<T> load)
    {
        ArgumentNullException.ThrowIfNull(load);
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        bool isStarted = bytes > 0 && TryStart(bytes);
        try
        {
            return load();
        }
        finally
        {
            if (isStarted)
            {
                End();
            }
        }
    }

    private static bool TryStart(long bytes)
    {
        try
        {
            return GCSettings.LatencyMode != GCLatencyMode.NoGCRegion && GC.TryStartNoGCRegion(bytes);
        }
        catch (InvalidOperationException)
        {
            // Another thread was first.
            return false;
        }
    }

    private static void End()
    {
        try
        {
            if (GCSettings.LatencyMode == GCLatencyMode.NoGCRegion)
            {
                GC.EndNoGCRegion();
            }
        }
        catch (InvalidOperationException)
        {
            // It ended by itself after the question, since the memory was used up.
        }
    }
}
