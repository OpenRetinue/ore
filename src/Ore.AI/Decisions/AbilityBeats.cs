// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Decisions;

/// <summary>When the beats of <see cref="UseAbilities.Every"/> pass, see <see cref="UseAbilities.Beats"/>.</summary>
public enum AbilityBeats
{
    /// <summary>All the time. The first comes at a random time within <see cref="UseAbilities.Every"/>.</summary>
    Always,

    /// <summary>Only in a fight. The first is there once the choice finds an enemy, and they rest once no choice of the brain finds one.</summary>
    InFight,
}
