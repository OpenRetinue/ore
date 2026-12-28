// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Orders;

internal enum ApproachTimer
{
    /// <summary>Looks whether the target has moved, or anything has come in between.</summary>
    Look,

    /// <summary>Looks which place the walk has chosen.</summary>
    Choice,

    /// <summary>Tries again without having heard that there is room.</summary>
    Retry,

    /// <summary>Looks in each step whether the blow is over after which they give room.</summary>
    Blow,

    /// <summary>Looks before the next <see cref="Look"/>: as a blow ends during which they stand still, and as the target comes to be where the next one lands.</summary>
    Sooner,
}
