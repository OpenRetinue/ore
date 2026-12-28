// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Groups;

/// <summary>Somebody has become a member of a group. The group and all its members are told.</summary>
/// <param name="Group">The group.</param>
/// <param name="Who">Who has joined it.</param>
public readonly record struct MemberJoined(EntityId Group, EntityId Who);
