// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Narrative.Quests;

/// <summary>A task has opened or is done. The world is told. One that is done as it opens is told once.</summary>
/// <param name="Quest">The quest.</param>
/// <param name="Task">The task.</param>
/// <param name="Before">How far it was.</param>
/// <param name="After">How far it is.</param>
public readonly record struct QuestTaskChanged(QuestDefinition Quest, QuestTask Task, QuestTaskState Before, QuestTaskState After);
