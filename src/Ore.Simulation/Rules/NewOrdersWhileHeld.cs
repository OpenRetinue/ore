// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>What happens to an order that arrives for somebody who is held.</summary>
public enum NewOrdersWhileHeld
{
    /// <summary>It is refused, and does not come later either.</summary>
    Refused,

    /// <summary>It takes its place in the line at once, and begins when the hold is over.</summary>
    TakenForLater,

    /// <summary>It is taken as if there were no hold.</summary>
    Taken,
}
