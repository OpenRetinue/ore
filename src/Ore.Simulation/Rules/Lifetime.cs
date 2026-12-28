// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>How long a rule lives at most. Each one ends also with those after it: what lives until its owner leaves ends when
/// the owner dies or is removed.</summary>
public enum Lifetime
{
    /// <summary>For what somebody does: it ends when the owner can no longer act.</summary>
    UntilDown,

    /// <summary>For what makes sense only in the active world.</summary>
    UntilAway,

    /// <summary>The default for what is attached during play, such as a poison.</summary>
    UntilDeath,

    /// <summary>The default for the rules that an entity is created with, and for those that stay awake while their owner is dead.</summary>
    UntilRemoved,
}
