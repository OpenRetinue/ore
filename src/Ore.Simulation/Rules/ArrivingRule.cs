// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>A rule that is to be attached, when it meets one that is in its stack already.</summary>
/// <param name="Parameters">Its parameters, as an earlier answer left them.</param>
/// <param name="Duration">How many seconds it would last.</param>
/// <param name="Source">Who attaches it, or the default for nobody.</param>
public readonly record struct ArrivingRule<TParameters>(TParameters Parameters, float Duration, EntityId Source)
    where TParameters : RuleParameters
{
    /// <summary>The rule that asks for it, or the default for the game. With <see cref="PresentRule.AttachedBy"/> an order can tell whether
    /// somebody repeats what they have ordered, or another one orders the same.</summary>
    public EntityId AttachedBy { get; init; }
}
