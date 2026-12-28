// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Ragdolls;

/// <summary>What becomes of a body when it dies.</summary>
public enum DeathBodyKind
{
    /// <summary>The host plays its clip of dying, and the body lies where it fell.</summary>
    Clip,

    /// <summary>It falls as a ragdoll until it lies still, and lies there.</summary>
    Ragdoll,

    /// <summary>It is removed, after <see cref="DeathBody.RemoveAfterSeconds"/>.</summary>
    Remove,
}
