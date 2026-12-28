// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Loot;

/// <summary>Which items an entry with <see cref="LootEntry{TItem}.Fits"/> takes when none has a level that it asks for.</summary>
public enum NearestLevels
{
    /// <summary>Those whose levels end the least below.</summary>
    Below,

    /// <summary>Those whose levels are the nearest, below or above.</summary>
    Any,

    /// <summary>None, so the entry gives nothing.</summary>
    None,
}
