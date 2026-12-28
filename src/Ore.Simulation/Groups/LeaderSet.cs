// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Groups;

/// <summary>It was said who is to lead a group. <see cref="LeaderChanged"/> tells who then does.</summary>
/// <param name="Group">The group.</param>
/// <param name="Who">The member, or the default for nobody in particular.</param>
public readonly record struct LeaderSet(EntityId Group, EntityId Who);
