// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Facts;

namespace Ore.Narrative.Quests;

internal sealed class QuestReads(QuestDefinition quest, FactNames names) : ConditionReads(
    [quest.StartsWhen.If, .. quest.Tasks.Select(task => task.When), .. quest.Outcomes.Select(outcome => outcome.When)],
    quest.Tasks.Select(task => task.Count),
    quest.Outcomes.SelectMany(outcome => outcome.Sets),
    names)
{
    public QuestDefinition Quest { get; } = quest;
}
