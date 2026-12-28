// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Narrative.Quests;

/// <summary>Gives the rewards of an outcome, such as by moving items to a member of the party. It is called once, in the step in which the
/// quest ends. If it fails, the quest has ended all the same, the failure is reported, and nothing of what it asked for happens.</summary>
/// <param name="rule">The rule of the quests, which asks for what is to happen. What it attaches has to last by itself.</param>
/// <param name="quest">The quest.</param>
/// <param name="outcome">The outcome.</param>
public delegate void GiveRewards(RuleContext rule, QuestDefinition quest, QuestOutcome outcome);
