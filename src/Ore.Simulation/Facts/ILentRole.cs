// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Facts;

/// <summary>One more role for a <see cref="FactScope"/>, such as the item with which an ability is used. A <see cref="GameName"/> can read more from it, such as what
/// is on offer for this use.</summary>
public interface ILentRole
{
    /// <summary>The role, which has to be added with <see cref="FactNames.AddRole"/>.</summary>
    string Role { get; }

    /// <summary>Who or what has the role.</summary>
    EntityId Who { get; }
}
