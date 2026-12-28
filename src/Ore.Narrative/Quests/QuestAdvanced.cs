// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Facts;

namespace Ore.Narrative.Quests;

/// <summary>What came of <see cref="AdvanceQuest"/>.</summary>
/// <param name="Before">How far the quest was.</param>
/// <param name="After">How far it is, or null if nothing has changed.</param>
/// <param name="Facts">What its outcome makes of the facts.</param>
internal readonly record struct QuestAdvanced(QuestProgress Before, QuestProgress? After, IReadOnlyList<FactSet> Facts);
