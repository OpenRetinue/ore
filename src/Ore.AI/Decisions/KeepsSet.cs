// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Lets an actor stay with their set of weapons for a while, as far as <see cref="UseAbilities.OtherSets"/> decides it. The brain attaches it.
/// Content calls it <c>ai:keeps-set</c>.</summary>
/// <param name="Seconds">For how long.</param>
public sealed record KeepsSet(float Seconds) : RuleParameters;

internal sealed class KeepsSetRule : Rule<KeepsSet>
{
    internal static readonly StackId Stack = new("ai:keeps-set");

    protected override StackId? GetStack(KeepsSet parameters) => Stack;

    protected override float GetDuration(KeepsSet parameters) => parameters.Seconds;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<KeepsSet> arriving) => StackAnswer.Renew(arriving.Duration);
}
