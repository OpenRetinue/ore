// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>For the parameters of an order that a rule can put before those of a player with <see cref="Placing.InFront"/>. While it is in front, whoever attacks keeps their turn and
/// their place around the target, and a stop of the player ends it too.</summary>
public interface IComesBetween
{
    /// <summary>Whether this one was put there, and nobody takes a step for it.</summary>
    bool ComesBetween { get; }
}
