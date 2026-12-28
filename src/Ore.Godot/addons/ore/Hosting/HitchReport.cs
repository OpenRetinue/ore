// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Globalization;

namespace Ore.Godot;

/// <summary>A frame that took longer than <see cref="HitchReporter.Threshold"/>, and what happened in it.</summary>
/// <param name="Frame">The time between the start of the process step of the last frame and of this one.</param>
/// <param name="Ticks">How many physics ticks the frame held.</param>
/// <param name="Phases">What the physics ticks of the frame spent in each part, added up.</param>
/// <param name="Collections">How many collections of each generation, from 0, happened in the frame.</param>
/// <param name="GcPause">The time that collections stopped the program in the frame.</param>
/// <param name="AllocatedBytes">What the main thread allocated in the frame.</param>
public readonly record struct HitchReport(
    TimeSpan Frame,
    int Ticks,
    HostPhases Phases,
    (int Generation0, int Generation1, int Generation2) Collections,
    TimeSpan GcPause,
    long AllocatedBytes)
{
    /// <summary>The time of the frame that the host did not spend in its ticks: other nodes, the physics of Godot, the drawing and the waiting.</summary>
    public TimeSpan Outside => Frame - Phases.Total;

    /// <summary>The line that <see cref="HitchReporter"/> writes to the log.</summary>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"Hitch {Frame.TotalMilliseconds:F1} ms: {Ticks} ticks ({Phases.Total.TotalMilliseconds:F1} ms: events {Phases.Events.TotalMilliseconds:F1}, step {Phases.Step.TotalMilliseconds:F1}, projectiles {Phases.Projectiles.TotalMilliseconds:F1}, bodies {Phases.Bodies.TotalMilliseconds:F1}, handlers {Phases.Handlers.TotalMilliseconds:F1}), outside {Outside.TotalMilliseconds:F1} ms, collections {Collections.Generation0}/{Collections.Generation1}/{Collections.Generation2} (paused {GcPause.TotalMilliseconds:F1} ms), allocated {AllocatedBytes / 1024.0:F0} KB");
}
