// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Why a rule sleeps. It can have several reasons at once, and wakes when the last is gone.</summary>
[Flags]
public enum SleepReasons
{
    /// <summary>It is awake.</summary>
    None = 0,

    /// <summary>The owner is dead, and the rule neither ends with that nor goes on.</summary>
    OwnerDead = 1,

    /// <summary>The owner is not in the active world.</summary>
    OwnerAway = 2,

    /// <summary>A claim holds the owner, such as a stun, and the rule says that it sleeps meanwhile.</summary>
    OwnerHeld = 4,

    /// <summary>Another use in the same stack is stronger and awake.</summary>
    NotStrongest = 8,

    /// <summary>The owner is an item that nobody wears, or that is in a set which was not chosen.</summary>
    NotInUse = 16,

    /// <summary>The owner is an item whose wearer lacks what it needs, the rule belongs to a skill of which the owner has no rank, or its
    /// <see cref="RuleParameters.While"/> fails.</summary>
    NeedFails = 32,
}
