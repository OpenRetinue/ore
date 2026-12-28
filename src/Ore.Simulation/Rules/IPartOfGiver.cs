// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>For the parameters of a rule that gives orders as a part of something larger, such as a line of steps for its scene. <see cref="WorldView.GetOrderGiver(EntityId)"/> then names that.</summary>
public interface IPartOfGiver
{
    /// <summary>The rule that it is a part of.</summary>
    EntityId Giver { get; }
}
