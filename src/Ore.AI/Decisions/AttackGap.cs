// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Decisions;

/// <summary>When something can come between two uses of an ability that repeats.</summary>
public enum AttackGap
{
    /// <summary>From its recovery on, so that no use is broken off.</summary>
    Recovery,

    /// <summary>At any time, so that a blow in its wind-up is broken off and begins anew.</summary>
    AtOnce,
}
