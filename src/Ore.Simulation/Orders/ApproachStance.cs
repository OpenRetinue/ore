// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Orders;

/// <summary>How an attacker goes to and stands at a place around the target.</summary>
internal enum ApproachStance
{
    /// <summary>They go to their place and stand there.</summary>
    AtPlace,

    /// <summary>They are on the way to a place that gives room to somebody who waits.</summary>
    GivesRoom,

    /// <summary>They stand where they are in place of going on to their place.</summary>
    Settled,

    /// <summary>Their place lies between those of others, whom they walk through.</summary>
    Overlaps,

    /// <summary>They walk up to the target without a turn or a place, and claim both once they are near. Whoever was stopped on the way waits with it.</summary>
    ComesNear,

    /// <summary>They wait, and had come near without a turn or a place before.</summary>
    CameNear,
}
