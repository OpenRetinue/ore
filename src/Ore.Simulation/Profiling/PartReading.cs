// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Profiling;

/// <summary>What was recorded for one part of the step.</summary>
/// <param name="Group">What kind of part it is.</param>
/// <param name="Name">The part: a phase, a rule or operation as the game declared it, a query or a choice.</param>
/// <param name="Calls">How often it ran.</param>
/// <param name="Elapsed">The time it took, with the parts that ran inside it.</param>
/// <param name="SelfElapsed">The time it took without the parts that ran inside it, so that these add up.</param>
/// <param name="AllocatedBytes">What was allocated on the stepping thread, with the parts that ran inside it.</param>
/// <param name="SelfAllocatedBytes">What was allocated without the parts that ran inside it.</param>
/// <param name="Examined">For a part that looks through rules or other things for those that answer: how many it looked at.</param>
/// <param name="Matched">For the same part: how many of them answered.</param>
public readonly record struct PartReading(
    PartGroup Group,
    string Name,
    long Calls,
    TimeSpan Elapsed,
    TimeSpan SelfElapsed,
    long AllocatedBytes,
    long SelfAllocatedBytes,
    long Examined = 0,
    long Matched = 0);
