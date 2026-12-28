// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Statuses;

/// <summary>Somebody has a status from now on. They are told.</summary>
/// <param name="Who">Who has it.</param>
/// <param name="Status">The status.</param>
/// <param name="Use">The use of the rule <c>statuses:active</c>, which <see cref="GameStatuses.FindChanges"/> takes.</param>
/// <param name="Source">Who gave it, or the default for nobody.</param>
public readonly record struct StatusBegan(EntityId Who, DefinitionId Status, EntityId Use, EntityId Source);

/// <summary>Somebody was given a status again that they had, and it has new numbers and its whole time. One whose time alone begins anew is not told.</summary>
/// <inheritdoc cref="StatusBegan"/>
public readonly record struct StatusRenewed(EntityId Who, DefinitionId Status, EntityId Use, EntityId Source);

/// <summary>Ends what somebody has of a status or of a kind of them, such as for an antidote. If they have none, nothing changes.</summary>
/// <param name="Who">Who.</param>
/// <param name="Status">The id of a status, or a kind of them.</param>
public readonly record struct EndStatus(EntityId Who, DefinitionId Status);

/// <summary>Somebody no longer has a status. It is not told of somebody who is removed.</summary>
/// <param name="Who">Who had it.</param>
/// <param name="Status">The status.</param>
/// <param name="Use">The use of the rule, which is over.</param>
/// <param name="Reason">Why: <see cref="EndReason.Finished"/> when its time is over or it was ended, and <see cref="EndReason.Replaced"/> when another of its kind took its place.</param>
public readonly record struct StatusEnded(EntityId Who, DefinitionId Status, EntityId Use, EndReason Reason);
