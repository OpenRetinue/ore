// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Groups;

/// <summary>Asks for a member to lead a group from now on, such as the character that the player has chosen. While that one is down, dead
/// or away, somebody else stands in, as <see cref="GroupOptions.FindStandIn"/> says.</summary>
/// <param name="Group">The group.</param>
/// <param name="Who">The member, or the default for nobody in particular.</param>
public readonly record struct SetLeader(EntityId Group, EntityId Who);
