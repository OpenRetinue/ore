// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Presentation.Loading;

// A worker that did not stop may still hand results to nobody, so no other is started while it runs.
internal static class AbandonedWorkers
{
    private static Thread? _abandoned;

    public static void Add(Thread worker) => _abandoned = worker;

    public static void ThrowIfAnyRuns()
    {
        if (_abandoned is { IsAlive: true } worker)
        {
            throw new InvalidOperationException($"The worker '{worker.Name}' of a world that was closed before did not stop.");
        }
    }
}
