// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>What a sleeping rule will hear of one that it attached, as <see cref="StartedRuleEnded"/> says.</summary>
/// <param name="Rule">The use that has ended.</param>
/// <param name="Reason">Why it ended.</param>
/// <param name="Why">The reason of a refusal, if it failed or was stopped.</param>
/// <param name="Kind">The kind of that refusal, or null if it had none.</param>
/// <param name="Condition">The name of the condition that stopped it.</param>
/// <param name="HadBegun">Whether it was ever awake.</param>
/// <param name="IsDone">Whether it has not ended but is done, as <see cref="StartedRuleDone"/> says.</param>
internal readonly record struct MissedEnd(WeakId Rule, EndReason Reason, string? Why, DefinitionId? Kind, string? Condition, bool HadBegun, bool IsDone = false);
