// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Narrative.Quests;

/// <summary>A quest has begun or ended. The world is told. One that begins and ends at once is told once.</summary>
/// <param name="Quest">The quest.</param>
/// <param name="Before">How far it was.</param>
/// <param name="After">How far it is.</param>
/// <param name="Outcome">How it has ended, or null if it has not.</param>
public readonly record struct QuestChanged(QuestDefinition Quest, QuestState Before, QuestState After, QuestOutcome? Outcome);
