// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Narrative.Quests;

/// <summary>Asks for a quest to go as far as the facts allow.</summary>
internal readonly record struct AdvanceQuest(QuestDefinition Quest, EntityId World);
