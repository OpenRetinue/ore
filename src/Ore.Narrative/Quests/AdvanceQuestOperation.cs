// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Quests;

/// <summary>Works out anew how far a quest is when it lands, so that asking twice does no harm. The quest and the facts of its outcome
/// change together.</summary>
[NoAllocation]
internal sealed class AdvanceQuestOperation(QuestLog log, FactNames names, ListKind<QuestEntry> quests)
    : Operation<AdvanceQuest, QuestAdvanced>
{
    private readonly QuestLog _log = log;
    private readonly FactNames _names = names;
    private readonly ListKind<QuestEntry> _quests = quests;

    protected override void Describe(in AdvanceQuest request, OperationScope scope)
    {
        scope.AddTarget(request.World);
        scope.AllowChange(request.World, _quests);
        scope.AllowFacts(request.World);
    }

    // A quest advances when its facts change and not in a steady step, so it makes its entries, facts and lists as it needs them.
    [IgnoreAllocation]
    protected override QuestAdvanced Resolve(in AdvanceQuest request, OperationRolls rolls)
    {
        DefinitionId id = request.Quest.Id;
        QuestProgress before = QuestProgress.Read(request.Quest, _log.GetEntries(rolls.World).Where(entry => entry.Quest == id));
        FactScope scope = new(_names, rolls.World);
        QuestProgress? after;
        try
        {
            after = before.Advance(request.Quest, scope);
        }
        catch (Exception error)
        {
            throw new InvalidOperationException($"A condition of the quest '{id}' failed: {error.Message}", error);
        }
        List<FactSet> facts = [];
        foreach (FactChange change in after?.Outcome?.Sets ?? [])
        {
            SetFact set = change.For(scope) with { Of = request.World };
            int known = facts.FindIndex(one => one.Fact == set.Fact);
            float was = known < 0 ? rolls.World.GetFact(set.Fact) : facts[known].After;
            FactSet one = new(set.Fact, request.World, known < 0 ? was : facts[known].Before, set.GetAfter(was));
            if (known < 0)
            {
                facts.Add(one);
            }
            else
            {
                facts[known] = one;
            }
        }
        return new(before, after, facts);
    }

    protected override bool CanBeReplaced(in QuestAdvanced outcome) => false;

    [IgnoreAllocation]
    protected override void Apply(in AdvanceQuest request, in QuestAdvanced outcome, OperationChanges changes)
    {
        if (outcome.After is not { } after)
        {
            return;
        }
        DefinitionId id = request.Quest.Id;
        changes.SetList<QuestEntry>(
            request.World, _quests, [.. _log.GetEntries(changes.World).Where(entry => entry.Quest != id), .. after.ToEntries(request.Quest)]);
        foreach (FactSet set in outcome.Facts.Where(set => set.HasChanged))
        {
            changes.SetFact(set);
        }
    }

    [IgnoreAllocation]
    protected override void Tell(in AdvanceQuest request, in QuestAdvanced outcome, OperationEvents events)
    {
        if (outcome.After is not { } after)
        {
            return;
        }
        QuestDefinition quest = request.Quest;
        QuestChanged changed = new(quest, outcome.Before.State, after.State, after.Outcome);
        if (after.State == QuestState.Active && changed.Before != changed.After)
        {
            events.Tell(changed);
        }
        for (int index = 0; index < after.Tasks.Length; index++)
        {
            if (after.Tasks[index] != outcome.Before.Tasks[index])
            {
                events.Tell(new QuestTaskChanged(quest, quest.Tasks[index], outcome.Before.Tasks[index], after.Tasks[index]));
            }
        }
        if (after.Outcome is null)
        {
            return;
        }
        events.Tell(changed);
        foreach (FactSet set in outcome.Facts.Where(set => set.HasChanged))
        {
            events.Tell(new FactChanged(set.Fact, set.Before, set.After, default));
        }
        if (after.Outcome.Rewards.Count > 0 || after.Outcome.Do.Count > 0)
        {
            events.Tell(new RewardsDue(quest, after.Outcome));
        }
    }
}
