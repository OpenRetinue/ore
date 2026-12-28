// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Physics;

/// <summary>What something solid stops. The fixed ground of a level stops all of it.</summary>
[Flags]
public enum SolidFor
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Nobody sees through it, as with smoke.</summary>
    Sight = 1,

    /// <summary>No shot flies through it, as with glass.</summary>
    Shots = 2,

    /// <summary>Both, as with a wall. Asked for, it finds what stops one of them or both.</summary>
    Everything = Sight | Shots,

    /// <summary>Only to ask for: what stops both, such as a wall, and neither glass nor smoke. A pointer asks for it, which passes what the player sees through and what
    /// a picture shows somebody in.</summary>
    Walls = 4,
}
