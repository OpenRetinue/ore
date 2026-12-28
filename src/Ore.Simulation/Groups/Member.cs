// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Groups;

/// <summary>Makes its owner a member of a group, until this rule ends. Content calls it <c>ore:member</c>.</summary>
/// <remarks>
/// Somebody is in one group at a time, so joining another ends this one as replaced. Who is down, dead or away stays a member. What
/// a group gives its members, such as an order to be careful, is bound to this rule with <see cref="Attach.BoundTo"/> and so ends on
/// leaving.
/// </remarks>
/// <param name="Group">An entity that was created with <see cref="NewEntity.IsGroup"/>.</param>
public sealed record Member(EntityId Group) : RuleParameters;
