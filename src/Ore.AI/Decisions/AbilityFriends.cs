// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Decisions;

/// <summary>For whom an ability counts that is for no enemy, see <see cref="UseAbilities.Friends"/>.</summary>
public enum AbilityFriends
{
    /// <summary>For the actor, the members of their group and whom they guard.</summary>
    Group,

    /// <summary>Also for everybody else within <see cref="AgainstEnemies.Within"/> whom the actor could see and with whom they are not hostile, whichever way they look.</summary>
    InSight,
}
