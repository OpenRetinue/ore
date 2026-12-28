// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;

namespace Ore.Simulation.Combat;

/// <summary>How a blow ended. One that did not hit can still do a share of its harm, see <see cref="BlowResult.Kept"/>.</summary>
public enum BlowEnd
{
    /// <summary>It hit, and nothing avoided it.</summary>
    Hit,

    /// <summary>The hit roll failed.</summary>
    Missed,

    /// <summary>An <see cref="AvoidanceStep"/> held that ends as a dodge, which is what one does unless it says otherwise.</summary>
    Dodged,

    /// <summary>An <see cref="AvoidanceStep"/> held that ends as a block.</summary>
    Blocked,
}
