// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Narrative.Quests;

/// <summary>How far a quest or one of its tasks is, as the world keeps it. What is unknown or hidden has no entry.</summary>
/// <param name="Quest">The name of the quest.</param>
/// <param name="Task">The name of the task, or null for the quest itself.</param>
/// <param name="IsDone">Whether the task is done. One that is not is open.</param>
/// <param name="Outcome">How the quest has ended, or null.</param>
/// <param name="HasFailed">Whether that outcome fails.</param>
internal readonly record struct QuestEntry(DefinitionId Quest, string? Task, bool IsDone, string? Outcome, bool HasFailed)
{
    public QuestState State => Outcome is null ? QuestState.Active : QuestState.Ended;
}
