// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Narrative.Quests;

/// <summary>A quest: when it begins, what there is to do, and how it can end. A game can build its own kind upon it, such as one with a
/// level.</summary>
public record QuestDefinition : IDefinition
{
    /// <param name="id">The id.</param>
    /// <param name="startsWhen">When it begins: <c>true</c> for a quest that is open from the start, or a condition.</param>
    /// <param name="tasks">What there is to do.</param>
    /// <param name="outcomes">How it can end. If several are reached at once, the first counts.</param>
    /// <exception cref="ArgumentException">It never begins, two tasks or outcomes have the same name, a task comes after one that is not there or in a
    /// circle after itself, there is no outcome that does not fail, or no outcome needs a task that is not optional.</exception>
    public QuestDefinition(DefinitionId id, FlagOrCondition startsWhen, IReadOnlyList<QuestTask> tasks, IReadOnlyList<QuestOutcome> outcomes)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(outcomes);
        (Id, StartsWhen, Tasks, Outcomes) = (id, startsWhen, tasks, outcomes);
        if (startsWhen.IsNever)
        {
            throw new ArgumentException("The quest never begins. 'startsWhen' is true or a condition.", nameof(startsWhen));
        }
        CheckNames([.. tasks.Select(task => task.Id)], "task");
        CheckNames([.. outcomes.Select(outcome => outcome.Id)], "outcome");
        if (outcomes.All(outcome => outcome.Fails))
        {
            throw new ArgumentException("A quest needs an outcome that does not fail.", nameof(outcomes));
        }
        Dictionary<string, QuestTask> byName = tasks.ToDictionary(task => task.Id, StringComparer.Ordinal);
        foreach ((string what, string after) in tasks.SelectMany(task => task.After.Select(after => ($"The task '{task.Id}'", after)))
            .Concat(outcomes.SelectMany(outcome => outcome.After.Select(after => ($"The outcome '{outcome.Id}'", after)))))
        {
            if (!byName.ContainsKey(after))
            {
                throw new ArgumentException($"{what} comes after '{after}', which is no task of the quest.", nameof(tasks));
            }
        }
        HashSet<string> canBeDone = new(StringComparer.Ordinal);
        while (tasks.FirstOrDefault(task => !canBeDone.Contains(task.Id) && task.After.All(canBeDone.Contains)) is { } next)
        {
            canBeDone.Add(next.Id);
        }
        if (tasks.FirstOrDefault(task => !canBeDone.Contains(task.Id)) is { } never)
        {
            throw new ArgumentException($"The task '{never.Id}' never opens, since tasks come after each other in a circle.", nameof(tasks));
        }
        HashSet<string> needed = new(StringComparer.Ordinal);
        Stack<string> waiting = new(outcomes.SelectMany(outcome => outcome.After));
        while (waiting.TryPop(out string? task))
        {
            if (needed.Add(task))
            {
                foreach (string before in byName[task].After)
                {
                    waiting.Push(before);
                }
            }
        }
        if (tasks.FirstOrDefault(task => !task.Optional && !needed.Contains(task.Id)) is { } useless)
        {
            throw new ArgumentException($"No outcome needs the task '{useless.Id}'. If that is meant, it is 'optional'.", nameof(tasks));
        }
    }

    /// <summary>The name that saves, conditions such as <c>quest_done</c> and other content call the quest by.</summary>
    public DefinitionId Id { get; }

    /// <summary>Holds when the quest begins. It is asked only while the quest is unknown.</summary>
    public FlagOrCondition StartsWhen { get; }

    /// <summary>What there is to do. It may be empty.</summary>
    public IReadOnlyList<QuestTask> Tasks { get; }

    /// <summary>How the quest can end. When several are reached at once, the first counts.</summary>
    public IReadOnlyList<QuestOutcome> Outcomes { get; }

    private static void CheckNames(IReadOnlyList<string> names, string what)
    {
        if (names.GroupBy(name => name, StringComparer.Ordinal).FirstOrDefault(same => same.Count() > 1) is { } twice)
        {
            throw new ArgumentException($"There are two with the name '{twice.Key}' for a {what}.", nameof(names));
        }
    }
}
