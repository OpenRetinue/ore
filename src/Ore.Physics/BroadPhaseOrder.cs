// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Physics;

/// <summary>The order in which a <see cref="BroadPhase"/> lists what it found.</summary>
public enum BroadPhaseOrder
{
    /// <summary>By the key of each entry, lowest first.</summary>
    ByKey,

    /// <summary>The nearest first, and those at the same distance by key.</summary>
    ByDistance,

    /// <summary>In no order, for a caller to whom it makes no difference.</summary>
    None,
}
