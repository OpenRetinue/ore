// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>How long something lasts that a rule has started.</summary>
public enum Lasts
{
    /// <summary>It does not end with the rule.</summary>
    ByItself,

    /// <summary>It ends when the rule does, or falls asleep because its owner died, is an item that was put away, or no longer meets a need or the condition of the rule. While the owner is only away it stays.</summary>
    WithRule,

    /// <summary>It ends when the rule ends or falls asleep, such as what an aura gives to others.</summary>
    WhileAwake,
}
