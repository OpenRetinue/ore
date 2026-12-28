// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Decisions;

/// <summary>From when on somebody counts as an attacker, see <see cref="AgainstEnemies.AttackersFrom"/>.</summary>
public enum AttackMoment
{
    /// <summary>Once they have done something to the actor, or to somebody whose harm the actor shares.</summary>
    Blow,

    /// <summary>As soon as they have an order against the actor, whom the actor guards, their leader, a member of their group, or somebody whom one of these has summoned.</summary>
    Order,
}
