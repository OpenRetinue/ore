// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>The phases of a tick, in their order. What ended before is removed ahead of the first one.</summary>
public enum StepPhase
{
    /// <summary>Right after what was asked for between two steps has landed.</summary>
    Orders,

    /// <summary>After the timers that are due, and after amounts have come back.</summary>
    Timers,

    /// <summary>Before anybody moves, for what an order does over time, such as to follow somebody.</summary>
    RunningOrders,

    /// <summary>After the bodies have moved.</summary>
    Movement,

    /// <summary>After the projectiles have flown.</summary>
    Hits,

    /// <summary>After it is known who has entered or left which volume.</summary>
    Volumes,

    /// <summary>Last, after the groups were settled, for whoever chooses what to do next.</summary>
    Decisions,
}
