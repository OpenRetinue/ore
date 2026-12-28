// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Why a rule ended.</summary>
public enum EndReason
{
    /// <summary>It ended itself, or the game ended it so.</summary>
    Finished,

    /// <summary>It ended itself, or the game ended it, since it could not do what it was for.</summary>
    Failed,

    /// <summary>Something else ended it, or the rule that it was to end with has ended.</summary>
    Cancelled,

    /// <summary>The owner was removed from the world.</summary>
    OwnerRemoved,

    /// <summary>The owner died, and the rule does not outlast that.</summary>
    OwnerDied,

    /// <summary>The owner went down and lives.</summary>
    OwnerWentDown,

    /// <summary>The owner left the active world.</summary>
    OwnerLeft,

    /// <summary>Something that it was bound to ended, died or was removed, or its owner is no longer in the volume of
    /// <see cref="Attach.WhileInside"/> and neither died nor left the active world.</summary>
    BondEnded,

    /// <summary>Another rule arrived in its stack and took its place.</summary>
    Replaced,
}
