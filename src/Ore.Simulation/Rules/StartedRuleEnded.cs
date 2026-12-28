// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Tells a rule that another one which it attached has ended, after that one was told. It is told too of one that was
/// never awake, such as one that waited until it was replaced, and of the rules of an entity that it created. A rule that sleeps
/// then hears it when it wakes, before <see cref="Awoke"/>. The other one can no longer be read by then, so whoever has to know
/// which it was remembers it as a <see cref="State.WeakId"/>.</summary>
/// <param name="Rule">The use of the rule that has ended.</param>
/// <param name="Reason">Why it ended.</param>
/// <param name="Why">Why it failed, or which condition stopped it. Who hears it only when it wakes is told the reason
/// alone.</param>
/// <param name="HadBegun">Whether it was ever awake.</param>
public readonly record struct StartedRuleEnded(EntityId Rule, EndReason Reason, Refusal? Why = null, bool HadBegun = true);
