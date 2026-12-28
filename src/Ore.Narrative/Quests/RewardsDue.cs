// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Narrative.Quests;

/// <summary>Tells the rule of the quests to give the rewards, apart from <see cref="QuestChanged"/>, so that a failure there drops nothing
/// else.</summary>
internal readonly record struct RewardsDue(QuestDefinition Quest, QuestOutcome Outcome);

/// <summary>Asks for one thing that an outcome does, or its rewards after all of them, in a call of its own.</summary>
internal readonly record struct QuestActs(EntityId World, QuestDefinition Quest, QuestOutcome Outcome, int Action);
