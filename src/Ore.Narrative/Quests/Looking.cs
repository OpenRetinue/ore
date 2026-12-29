// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Facts;

namespace Ore.Narrative.Quests;

/// <summary>What a world keeps for looking at its quests: which are due, and the lists for it, so that a look makes nothing new.</summary>
internal sealed class Looking
{
    public static Looking Of(WorldView world) => world.PerWorld<Looking>();

    private QuestTaskState[] _tasks = [];

    // The first entry of each quest, by its place among all quests, and the next one of the same quest for each entry. Each is one more than its index, and 0 is none.
    private int[] _first = [];
    private int[] _next = [];

    /// <summary>Whether all quests are due, as they are in a world that has just been made or loaded.</summary>
    public bool All { get; set; } = true;

    /// <summary>Whether those that ask for other quests are due.</summary>
    public bool ForQuests { get; set; }

    /// <summary>Whether those that read what nobody is told of are due.</summary>
    public bool ForWhatIsNotTold { get; set; }

    /// <summary>The facts whose readers are due.</summary>
    public List<string> Facts { get; } = [];

    /// <summary>The tick in which a look has asked for quests and another follows once they have moved, or -1.</summary>
    public long FollowedIn { get; set; } = -1;

    public List<QuestEntry> Entries { get; } = [];

    /// <summary>Whether conditions are asked now, while no quest moves and the sorted entries are those of the world.</summary>
    public bool IsAsking { get; private set; }

    public List<QuestDefinition> Moving { get; } = [];

    [NoAllocation]
    public bool IsDue(QuestReads reads)
    {
        if (All || (ForQuests && reads.AsksForQuests) || (ForWhatIsNotTold && reads.AsksForWhatIsNotTold))
        {
            return true;
        }
        for (int at = 0; at < Facts.Count; at++)
        {
            if (reads.Facts.Contains(Facts[at]))
            {
                return true;
            }
        }
        return false;
    }

    [NoAllocation]
    public void ClearDue()
    {
        All = ForQuests = ForWhatIsNotTold = false;
        Facts.Clear();
    }

    // Made when a quest has more tasks than any that was looked at before.
    [IgnoreAllocation]
    private void Grow(int count) => _tasks = new QuestTaskState[count];

    // Made when there are more entries than at any look before.
    [IgnoreAllocation]
    private void Grow(int quests, int entries) => (_first, _next) = (new int[quests], new int[Math.Max(entries, 2 * _next.Length)]);

    /// <summary>Sorts <see cref="Entries"/> by quest, for <see cref="Advances"/>.</summary>
    /// <param name="places">The place of each quest among all.</param>
    [NoAllocation]
    public void SortByQuest(Dictionary<DefinitionId, int> places)
    {
        if (_first.Length != places.Count || _next.Length < Entries.Count)
        {
            Grow(places.Count, Entries.Count);
        }
        Array.Clear(_first);
        DefinitionId quest = default;
        int place = -1;
        for (int at = Entries.Count - 1; at >= 0; at--)
        {
            // Those of one quest mostly follow each other.
            if (Entries[at].Quest != quest)
            {
                quest = Entries[at].Quest;
                place = places.TryGetValue(quest, out int found) ? found : -1;
            }
            if (place >= 0)
            {
                (_next[at], _first[place]) = (_first[place], at + 1);
            }
        }
    }

    /// <summary>The entry of a quest itself, from those that were sorted last.</summary>
    [NoAllocation]
    public bool TryFind(int place, out QuestEntry found)
    {
        for (int at = _first[place]; at > 0; at = _next[at - 1])
        {
            found = Entries[at - 1];
            if (found.Task is null)
            {
                return true;
            }
        }
        found = default;
        return false;
    }

    /// <summary>Whether the facts move a quest on, from the entries that were sorted last.</summary>
    [NoAllocation]
    public bool Advances(QuestDefinition quest, int place, FactScope scope)
    {
        if (_tasks.Length < quest.Tasks.Count)
        {
            Grow(quest.Tasks.Count);
        }
        Span<QuestTaskState> tasks = _tasks.AsSpan(0, quest.Tasks.Count);
        tasks.Clear();
        QuestState state = QuestState.Unknown;
        for (int at = _first[place]; at > 0; at = _next[at - 1])
        {
            QuestEntry entry = Entries[at - 1];
            if (entry.Task is null)
            {
                if (entry.State == QuestState.Ended)
                {
                    return false;
                }
                state = entry.State;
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
        IsAsking = true;
        try
        {
            return QuestProgress.Advance(quest, state, tasks, scope, out _) != Advanced.Nothing;
        }
        finally
        {
            IsAsking = false;
        }
    }
}
