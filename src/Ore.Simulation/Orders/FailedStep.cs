// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Orders;

/// <summary>What becomes of a line of orders when one of its steps fails.</summary>
public enum FailedStep
{
    /// <summary>The steps after it end too, unless it had only lost its target. So nobody walks on foot to where the step before should have brought them.</summary>
    EndsTheLine,

    /// <summary>It is left out, and the next one has its turn.</summary>
    IsLeftOut,
}
