// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Actors;

/// <summary>Whether an actor can act, only lives or is dead.</summary>
public enum LifeCondition
{
    /// <summary>It lives and can act, as far as its rules let it.</summary>
    Up,

    /// <summary>It cannot act, but it lives: its rules go on, and healing can wake it.</summary>
    Down,

    /// <summary>Healing does nothing for it. It has to be brought back.</summary>
    Dead,
}
