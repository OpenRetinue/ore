// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Orders;

/// <summary>For the parameters of an <see cref="Rules.IAction"/> during which its owner does not follow the target. The <see cref="Approach"/> of the order that attached the action, or of one
/// that sleeps behind it, takes no step until the action is over, and keeps its place and its turn. Any other order moves them as ever.</summary>
public interface IStandsStill
{
    /// <summary>Whether they stand still during this one.</summary>
    bool StandsStill { get; }
}
