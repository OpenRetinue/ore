// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>What happens to a link when the entity it leads to is removed.</summary>
public enum TargetRemoval
{
    /// <summary>The link is cleared, and its source stays. A party member outlives the party.</summary>
    ClearLink,

    /// <summary>The source is removed too, as an item goes with its holder.</summary>
    RemoveSource,
}
