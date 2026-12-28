// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Projectiles;

/// <summary>Why a projectile is in <see cref="World.ProjectileChanges"/>, apart from its flight.</summary>
[Flags]
public enum ProjectileChangeCauses
{
    /// <summary>Nothing but its flight.</summary>
    None = 0,

    /// <summary>It was created.</summary>
    New = 1,

    /// <summary>It has returned to the active world, or the world was loaded.</summary>
    Put = 2,

    /// <summary>It was removed or has left the active world.</summary>
    Gone = 4,

    /// <summary>A hit has stopped it. If it is not gone, it flies on from there, such as after a bounce.</summary>
    Hit = 8,

    /// <summary>Somebody has turned it away, see <see cref="ProjectileDeflected"/>. If it is not gone, it flies on from there.</summary>
    Deflected = 16,
}
