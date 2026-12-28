// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Narrative.Quests;

/// <summary>Something to do in a quest. It is done when its condition holds while it is open, or when it has counted far enough, and then
/// it stays done.</summary>
public sealed record QuestTask
{
    /// <param name="id">The name, unique in the quest.</param>
    /// <param name="after">The tasks that have to be done before it opens. Without them it opens with the quest.</param>
    /// <param name="when">The condition.</param>
    /// <param name="count">What to count, in place of a condition.</param>
    /// <param name="to">How far.</param>
    /// <param name="optional">Whether the quest can end without it. It says so for the check of the content alone.</param>
    /// <param name="at">The names of where it leads. Without them it leads nowhere.</param>
    /// <exception cref="ArgumentException">It has no name, or not exactly one of a condition and a count with its number above 0.</exception>
    public QuestTask(
        string id, IReadOnlyList<string>? after = null, Condition? when = null, Formula? count = null, float? to = null, bool optional = false,
        IReadOnlyList<DefinitionId>? at = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (when is null == count is null || count is null != to is null || to is not (null or (> 0 and < float.PositiveInfinity)))
        {
            throw new ArgumentException($"The task '{id}' needs either 'when', or 'count' and a number above 0 in 'to'.", nameof(when));
        }
        (Id, After, When, Count, To, Optional, At) = (id, after ?? [], when, count, to, optional, at ?? []);
    }

    /// <summary>The name, unique in the quest.</summary>
    public string Id { get; }

    /// <summary>The tasks that have to be done before this one opens.</summary>
    public IReadOnlyList<string> After { get; }

    /// <summary>Holds when the task is done, while it is open. Null for a task that counts.</summary>
    public Condition? When { get; }

    /// <summary>What a task that counts counts, in place of a condition. Null for a task with a condition.</summary>
    public Formula? Count { get; }

    /// <summary>How far to count, above 0 and finite. Null for a task with a condition.</summary>
    public float? To { get; }

    /// <summary>Whether the quest can end without the task. It only silences the check of the content that an outcome needs it.</summary>
    public bool Optional { get; }

    /// <summary>Where it leads, such as for a marker on a map: things of the levels, arrivals, or roles of <see cref="QuestOptions.Roles"/>. <see cref="QuestLog.FindPlaces"/> says where
    /// they are.</summary>
    public IReadOnlyList<DefinitionId> At { get; }
}
