// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Facts;

namespace Ore.Narrative.Quests;

internal enum Advanced
{
    Nothing,
    Active,
    Ended,
}

/// <summary>How far one quest is.</summary>
/// <param name="State">The quest.</param>
/// <param name="Outcome">How it has ended, if it has and the content still has that outcome.</param>
/// <param name="Tasks">Its tasks, in the order of the definition.</param>
internal sealed record QuestProgress(QuestState State, QuestOutcome? Outcome, QuestTaskState[] Tasks)
{
    public static QuestProgress Read(QuestDefinition quest, IEnumerable<QuestEntry> entries)
    {
        QuestState state = QuestState.Unknown;
        QuestOutcome? outcome = null;
        QuestTaskState[] tasks = new QuestTaskState[quest.Tasks.Count];
        foreach (QuestEntry entry in entries)
        {
            if (entry.Task is null)
            {
                state = entry.State;
                outcome = quest.Outcomes.FirstOrDefault(one => one.Id == entry.Outcome);
                continue;
            }
            for (int index = 0; index < tasks.Length; index++)
            {
                if (quest.Tasks[index].Id == entry.Task)
                {
                    tasks[index] = entry.IsDone ? QuestTaskState.Done : QuestTaskState.Open;
                }
            }
        }
        return new QuestProgress(state, outcome, tasks);
    }

    /// <summary>How far it is with the facts as they are, or null if nothing changes.</summary>
    public QuestProgress? Advance(QuestDefinition quest, FactScope scope)
    {
        QuestTaskState[] tasks = [.. Tasks];
        return Advance(quest, State, tasks, scope, out QuestOutcome? outcome) switch
        {
            Advanced.Ended => new QuestProgress(QuestState.Ended, outcome, tasks),
            Advanced.Active => new QuestProgress(QuestState.Active, null, tasks),
            _ => null,
        };
    }

    /// <summary>Moves the states of the tasks on as far as the facts allow, in place.</summary>
    [NoAllocation]
    public static Advanced Advance(QuestDefinition quest, QuestState state, Span<QuestTaskState> tasks, FactScope scope, out QuestOutcome? outcome)
    {
        outcome = null;
        if (state == QuestState.Ended || (state == QuestState.Unknown && !(quest.StartsWhen.If?.Holds(scope) ?? quest.StartsWhen.IsAlways)))
        {
            return Advanced.Nothing;
        }
        bool hasChanged = state == QuestState.Unknown;
        bool goesOn;
        do
        {
            goesOn = false;
            for (int index = 0; index < tasks.Length; index++)
            {
                QuestTask task = quest.Tasks[index];
                if (tasks[index] == QuestTaskState.Done || (tasks[index] == QuestTaskState.Hidden && !AreDone(quest, tasks, task.After)))
                {
                    continue;
                }
                QuestTaskState now = (task.When?.Holds(scope) ?? task.Count!.Evaluate(scope) >= task.To) ? QuestTaskState.Done : QuestTaskState.Open;
                goesOn |= now != tasks[index];
                tasks[index] = now;
            }
            hasChanged |= goesOn;
        }
        while (goesOn);
        for (int index = 0; index < quest.Outcomes.Count; index++)
        {
            QuestOutcome one = quest.Outcomes[index];
            if (AreDone(quest, tasks, one.After) && (one.When?.Holds(scope) ?? true))
            {
                outcome = one;
                return Advanced.Ended;
            }
        }
        return hasChanged ? Advanced.Active : Advanced.Nothing;
    }

    private static bool AreDone(QuestDefinition quest, ReadOnlySpan<QuestTaskState> tasks, IReadOnlyList<string> names)
    {
        for (int at = 0; at < names.Count; at++)
        {
            for (int index = 0; index < tasks.Length; index++)
            {
                if (quest.Tasks[index].Id == names[at] && tasks[index] != QuestTaskState.Done)
                {
                    return false;
                }
            }
        }
        return true;
    }

    public IEnumerable<QuestEntry> ToEntries(QuestDefinition quest)
    {
        DefinitionId id = quest.Id;
        yield return new QuestEntry(id, null, false, Outcome?.Id, Outcome?.Fails ?? false);
        for (int index = 0; index < Tasks.Length; index++)
        {
            if (Tasks[index] != QuestTaskState.Hidden)
            {
                yield return new QuestEntry(id, quest.Tasks[index].Id, Tasks[index] == QuestTaskState.Done, null, false);
            }
        }
    }
}
