// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Combat;

/// <summary>Which blows something is about, such as <see cref="Abilities.AbilityHits"/>.</summary>
public enum HitReach
{
    /// <summary>Every blow.</summary>
    Both,

    /// <summary>Blows struck in hand.</summary>
    Melee,

    /// <summary>Blows that have left their source, such as shots.</summary>
    Ranged,
}
