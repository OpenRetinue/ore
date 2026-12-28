// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Abilities;

/// <summary>The checks before somebody uses an ability, for whoever leaves some of them out of <see cref="Abilities.CheckInOrder"/>, which has them in their order.</summary>
[Flags]
internal enum AbilityChecks
{
    None = 0,

    /// <summary>Whether an order may start it, and not only an event.</summary>
    Ordered = 1,

    /// <summary>Whether the user can act.</summary>
    User = 2,

    /// <summary>Whether something holds the user back.</summary>
    Holds = 4,

    /// <summary>Whether it is for this target.</summary>
    Target = 8,

    /// <summary>Whether the item is there and has a use left.</summary>
    Item = 16,

    Needs = 32,

    /// <summary>The cooldown, the costs and the limit of what it leaves behind.</summary>
    Price = 64,

    /// <summary>Whether somebody lacks what an item gives.</summary>
    Missing = 128,

    /// <summary>Whether the target is far enough away.</summary>
    Least = 256,

    /// <summary>Whether the target is in range and in sight.</summary>
    Reach = 512,

    /// <summary>Whether the weight of the attack is a number.</summary>
    Weight = 1024,

    /// <summary>Whether somebody whom it creates finds free ground.</summary>
    Room = 2048,
}
