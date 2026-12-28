// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using Godot;

namespace Ore.Godot;

/// <summary>
/// What a game does as the last thing before it quits. A wrapper of an engine object that nobody disposed of is freed by a finalizer, on a thread of its own. If that
/// happens while Godot shuts down, the thread uses parts of the engine that are gone, which can crash the game at its end (godotengine/godot issue 119984, open as of
/// Godot 4.8). To let the finalizers finish first is the workaround that is known there.
/// </summary>
public static class Finalizers
{
    /// <summary>Runs the finalizers until nothing is left for them. An object that another one holds is let go only when that is destroyed, so each round frees the
    /// next layer, and a round can take some tens of milliseconds. Call it on the main thread, once the sounds are stopped and the scene of the game is freed.</summary>
    /// <param name="mostRounds">After how many rounds it gives up, with a warning in the log.</param>
    /// <returns>Whether a round came to change nothing.</returns>
    /// <exception cref="ArgumentOutOfRangeException">There is no round.</exception>
    public static bool RunBeforeQuitting(int mostRounds = 12)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(mostRounds, 1);
        (long Pending, double Objects) before = default;
        for (int round = 0; round < mostRounds; round++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            // Neither of them comes to zero, so it is over when both stay as they are.
            (long Pending, double Objects) now = (GC.GetGCMemoryInfo().FinalizationPendingCount, Performance.GetMonitor(Performance.Monitor.ObjectCount));
            if (round > 0 && now == before)
            {
                return true;
            }
            before = now;
        }
        GD.PushWarning($"After {mostRounds} rounds the finalizers still let go of engine objects, so the game may crash while it quits.");
        return false;
    }
}
