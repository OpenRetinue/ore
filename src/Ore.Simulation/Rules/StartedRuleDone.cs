// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Tells a rule that another one which it attached has done what it was for and goes on, as that one says with <see cref="RuleContext.TellDone"/>. From
/// then on the two have nothing to do with each other: the other one does not end with it, and it hears no <see cref="StartedRuleEnded"/> of it. A rule that sleeps
/// hears this when it wakes, before <see cref="Awoke"/>.</summary>
/// <param name="Rule">The use of the rule that is done.</param>
public readonly record struct StartedRuleDone(EntityId Rule);
