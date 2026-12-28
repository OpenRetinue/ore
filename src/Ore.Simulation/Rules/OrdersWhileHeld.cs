// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>What happens to the orders of somebody who is held.</summary>
public enum OrdersWhileHeld
{
    /// <summary>They sleep and go on when the hold is over. Their actions end.</summary>
    Paused,

    /// <summary>They end as cancelled, with their actions.</summary>
    Ended,

    /// <summary>They go on, with their actions and whatever else they started.</summary>
    GoingOn,
}
