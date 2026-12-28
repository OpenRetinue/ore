// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Narrative.Quests;

/// <summary>A quest as a journal shows it.</summary>
/// <param name="Quest">The quest.</param>
/// <param name="State">How far it is.</param>
/// <param name="Outcome">How it has ended. It is null if it has not, or if the content no longer has that outcome.</param>
/// <param name="Tasks">Its tasks, in the order of the content, also those that are hidden.</param>
public sealed record QuestView(QuestDefinition Quest, QuestState State, QuestOutcome? Outcome, IReadOnlyList<QuestTaskView> Tasks);
