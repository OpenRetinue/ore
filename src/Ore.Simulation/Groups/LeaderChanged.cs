// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Groups;

/// <summary>Somebody else leads a group now. The group and all its members are told.</summary>
/// <param name="Group">The group.</param>
/// <param name="Before">Who led it before, who may be gone, or the default for nobody.</param>
/// <param name="Now">Who leads it now, or the default for nobody, such as when all are down.</param>
public readonly record struct LeaderChanged(EntityId Group, EntityId Before, EntityId Now);
