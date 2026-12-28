// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>What one rule contributed to a value.</summary>
/// <param name="Stage">How it counts.</param>
/// <param name="Amount">The number.</param>
/// <param name="Priority">For <see cref="ContributionStage.Set"/>, which one wins.</param>
/// <param name="Rule">The use of the rule that contributed it.</param>
/// <param name="Owner">What the rule is attached to.</param>
public readonly record struct Contribution(
    ContributionStage Stage, double Amount, int Priority, EntityId Rule, EntityId Owner);
