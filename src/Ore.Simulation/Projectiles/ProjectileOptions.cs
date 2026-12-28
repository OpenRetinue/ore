// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>How a game uses projectiles.</summary>
public sealed record ProjectileOptions
{
    /// <summary>Whether a projectile, which comes first, strikes a body on its way or passes it, such as a friend. It may only read. What
    /// it needs to know of the shooter belongs in a state of the projectile, since the shooter can be gone. Whom a shot of an ability
    /// counts for is <see cref="Abilities.Abilities.GetSourceOfShot"/>, which need not be its shooter. Without it, a projectile
    /// meets everybody except the dead and its shooter.</summary>
    public Func<WorldView, EntityId, EntityId, bool>? Meets { get; init; }

    /// <summary>How often <see cref="IDeflectProjectiles"/> can turn away one projectile, so that it does not fly to and fro between two who both do. After that it strikes.</summary>
    public int MostDeflections
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
        }
    }
    = 4;
}
