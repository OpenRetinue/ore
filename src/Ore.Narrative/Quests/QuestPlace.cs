// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Regions;

namespace Ore.Narrative.Quests;

/// <summary>A place to which an open task leads, from <see cref="QuestLog.FindPlaces"/>.</summary>
/// <param name="Quest">The quest.</param>
/// <param name="Task">The task.</param>
/// <param name="Place">Where it is now.</param>
public readonly record struct QuestPlace(QuestDefinition Quest, QuestTask Task, NamedPlace Place);
