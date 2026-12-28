// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Groups;

/// <summary>Somebody is no member of a group any more. The group, those who are still in it and whoever left are told, as far as they
/// exist.</summary>
/// <param name="Group">The group. If it has no members now, it is removed in the same step.</param>
/// <param name="Who">Who has left.</param>
/// <param name="Reason">Why, such as <see cref="EndReason.Replaced"/> for joining another group, <see cref="EndReason.OwnerRemoved"/>, or
/// <see cref="EndReason.BondEnded"/> if the group was removed.</param>
public readonly record struct MemberLeft(EntityId Group, EntityId Who, EndReason Reason);
