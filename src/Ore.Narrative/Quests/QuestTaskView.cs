// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Narrative.Quests;

/// <summary>A task as a journal shows it.</summary>
/// <param name="Task">The task.</param>
/// <param name="State">How far it is.</param>
/// <param name="Count">For a task that counts, how far it has counted. This can fall while the task is open, and is
/// <see cref="QuestTask.To"/> once it is done. Any other has 0.</param>
public readonly record struct QuestTaskView(QuestTask Task, QuestTaskState State, float Count);
