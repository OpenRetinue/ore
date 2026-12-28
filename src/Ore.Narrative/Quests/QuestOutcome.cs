// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;

namespace Ore.Narrative.Quests;

/// <summary>One way in which a quest can end.</summary>
public sealed record QuestOutcome
{
    /// <param name="id">The name, unique in the quest.</param>
    /// <param name="after">The tasks that have to be done.</param>
    /// <param name="when">What has to hold besides.</param>
    /// <param name="fails">Whether the quest has failed with it.</param>
    /// <param name="sets">The facts that it changes.</param>
    /// <param name="rewards">What it gives.</param>
    /// <param name="do">What happens when the quest ends with it, as for a trigger, but only the roles of <see cref="QuestOptions.Roles"/> can get a rule, and no thing of a level.</param>
    /// <exception cref="ArgumentException">It has no name, or neither tasks nor a condition.</exception>
    public QuestOutcome(
        string id,
        IReadOnlyList<string>? after = null,
        Condition? when = null,
        bool fails = false,
        IReadOnlyList<FactChange>? sets = null,
        IReadOnlyList<QuestReward>? rewards = null,
        IReadOnlyList<GameAction>? @do = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (after is not { Count: > 0 } && when is null)
        {
            throw new ArgumentException($"The outcome '{id}' needs 'after', 'when' or both.", nameof(after));
        }
        (Id, After, When, Fails, Sets, Rewards, Do) = (id, after ?? [], when, fails, sets ?? [], rewards ?? [], @do ?? []);
    }

    /// <summary>The name, unique in the quest. Saves keep it, so renaming it affects them.</summary>
    public string Id { get; }

    /// <summary>The tasks that all have to be done.</summary>
    public IReadOnlyList<string> After { get; }

    /// <summary>What has to hold besides, or null, which counts as holding.</summary>
    public Condition? When { get; }

    /// <summary>Whether the quest has failed with this outcome.</summary>
    public bool Fails { get; }

    /// <summary>Facts that change together with the end of the quest.</summary>
    public IReadOnlyList<FactChange> Sets { get; }

    /// <summary>What the outcome gives.</summary>
    public IReadOnlyList<QuestReward> Rewards { get; }

    /// <summary>What happens when the quest ends with this outcome.</summary>
    public IReadOnlyList<GameAction> Do { get; }
}
