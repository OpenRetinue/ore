// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Content;

namespace Ore.Characters.Progression;

/// <summary>
/// Ranks of skills and attributes that are chosen but not bought yet. A screen adds and takes back, and sends
/// <see cref="Added"/> when the player confirms. The simulation adds the same to a plan of its own, so both go by the same
/// answer.
/// </summary>
public sealed class RankPlan
{
    private readonly IRankRules _rules;
    private readonly ImmutableDictionary<DefinitionId, int> _before;

    /// <param name="bought">The ranks that are bought. Those that are lent are not in it.</param>
    /// <param name="rules">What the game says about the character.</param>
    public RankPlan(ImmutableDictionary<DefinitionId, int> bought, IRankRules rules)
    {
        ArgumentNullException.ThrowIfNull(bought);
        ArgumentNullException.ThrowIfNull(rules);
        _rules = rules;
        _before = bought;
        Bought = bought;
    }

    /// <summary>What was added, one rank each, in the order in which it was chosen.</summary>
    public ImmutableArray<DefinitionId> Added { get; private set; } = [];

    /// <summary>The bought ranks once the plan is carried out.</summary>
    public ImmutableDictionary<DefinitionId, int> Bought { get; private set; }

    /// <summary>The points that are left once the plan is carried out. They are negative if the game has become dearer
    /// since something was bought.</summary>
    public int GetPointsLeft(DefinitionId points) => _rules.Ask(Bought, rules => GetPointsLeft(points, Bought, rules));

    private static int GetPointsLeft(DefinitionId points, ImmutableDictionary<DefinitionId, int> ranks, IRankRules rules)
    {
        int left = rules.GetEarnedPoints(points, ranks);
        foreach ((DefinitionId id, int bought) in ranks)
        {
            for (int rank = 1; rank <= bought; rank++)
            {
                foreach (RankCost cost in rules.GetCosts(id, rank, ranks))
                {
                    left -= cost.Points == points ? cost.Amount ?? 0 : 0;
                }
            }
        }
        return left;
    }

    /// <summary>Everything that stands in the way of one more rank, or nothing if it can be added.</summary>
    public ImmutableArray<RankProblem> GetProblems(DefinitionId id)
    {
        int rank = Bought.GetValueOrDefault(id) + 1;
        ImmutableArray<RankProblem>.Builder problems = ImmutableArray.CreateBuilder<RankProblem>();
        if (_rules.Ask(Bought, rules => FindCosts(id, rank, rules, problems)) is not { } costs)
        {
            return problems.DrainToImmutable();
        }
        // A cost can read the ranks, so this rank and what was bought can become dearer too, also for other points.
        ImmutableDictionary<DefinitionId, int> after = Bought.SetItem(id, rank);
        Dictionary<DefinitionId, int> missing = _rules.Ask(after, rules => FindMissing(after, rules));
        foreach (RankCost cost in costs)
        {
            if (cost.Amount is null)
            {
                problems.Add(new RankProblem(id, rank, RankProblemKind.UnknownCost, cost.Points));
            }
            else if (cost.Amount > 0 && missing.Remove(cost.Points, out int points))
            {
                problems.Add(new RankProblem(id, rank, RankProblemKind.Points, cost.Points, points));
            }
        }
        foreach ((DefinitionId points, int count) in missing.OrderBy(static one => one.Key.Value, StringComparer.Ordinal))
        {
            // Those that were missing before are no reason to refuse what costs none of them.
            if (count > -GetPointsLeft(points))
            {
                problems.Add(new RankProblem(id, rank, RankProblemKind.Points, points, count));
            }
        }
        return problems.DrainToImmutable();
    }

    // Of which points the ranks cost more than there are, and how many more.
    private static Dictionary<DefinitionId, int> FindMissing(ImmutableDictionary<DefinitionId, int> ranks, IRankRules rules)
    {
        Dictionary<DefinitionId, int> missing = [];
        foreach ((DefinitionId id, int bought) in ranks)
        {
            for (int rank = 1; rank <= bought; rank++)
            {
                foreach (RankCost cost in rules.GetCosts(id, rank, ranks))
                {
                    missing[cost.Points] = missing.GetValueOrDefault(cost.Points) + (cost.Amount ?? 0);
                }
            }
        }
        foreach (DefinitionId points in missing.Keys.ToArray())
        {
            missing[points] -= rules.GetEarnedPoints(points, ranks);
            if (missing[points] <= 0)
            {
                missing.Remove(points);
            }
        }
        return missing;
    }

    // What the rank costs, or null if there is no such rank. Whatever else is in the way goes to the problems.
    private ImmutableArray<RankCost>? FindCosts(DefinitionId id, int rank, IRankRules rules, ImmutableArray<RankProblem>.Builder problems)
    {
        int highest = rules.GetHighestRank(id, Bought);
        if (rank > highest)
        {
            problems.Add(new RankProblem(id, rank - 1, highest <= 0 ? RankProblemKind.Unavailable : RankProblemKind.HighestRank));
            return null;
        }
        foreach (DefinitionId reason in rules.GetUnmetNeeds(id, rank, Bought))
        {
            problems.Add(new RankProblem(id, rank, RankProblemKind.Need, reason));
        }
        return rules.GetCosts(id, rank, Bought);
    }

    /// <summary>What to show of a skill or an attribute.</summary>
    /// <param name="id">The skill or attribute.</param>
    /// <param name="lent">The ranks that items and effects lend. They change what is shown and never the problems.</param>
    public RankPreview GetPreview(DefinitionId id, int lent = 0)
    {
        int now = Bought.GetValueOrDefault(id) + lent;
        ImmutableArray<RankProblem> problems = GetProblems(id);
        bool isLast = problems is [{ Kind: RankProblemKind.Unavailable or RankProblemKind.HighestRank }];
        return new RankPreview(now, isLast ? null : now + 1, problems);
    }

    /// <summary>Adds one rank, if nothing stands in its way.</summary>
    public bool TryAdd(DefinitionId id)
    {
        if (!GetProblems(id).IsEmpty)
        {
            return false;
        }
        Added = Added.Add(id);
        Bought = Bought.SetItem(id, Bought.GetValueOrDefault(id) + 1);
        return true;
    }

    /// <summary>Adds several ranks in their order, or none of them.</summary>
    /// <returns>Everything that stands in the way of the first one that cannot be added, or nothing.</returns>
    public ImmutableArray<RankProblem> AddAll(IEnumerable<DefinitionId> ranks)
    {
        ArgumentNullException.ThrowIfNull(ranks);
        (ImmutableArray<DefinitionId> added, ImmutableDictionary<DefinitionId, int> bought) = (Added, Bought);
        foreach (DefinitionId id in ranks)
        {
            if (!TryAdd(id))
            {
                ImmutableArray<RankProblem> problems = GetProblems(id);
                (Added, Bought) = (added, bought);
                return problems;
            }
        }
        return [];
    }

    /// <summary>Takes back the last added rank of something, and everything added after it that cannot be had without
    /// it.</summary>
    /// <returns>What was taken back, or nothing if no rank of it was added.</returns>
    public ImmutableArray<DefinitionId> TakeBack(DefinitionId id)
    {
        int last = Added.LastIndexOf(id);
        if (last < 0)
        {
            return [];
        }
        ImmutableArray<DefinitionId> added = Added.RemoveAt(last);
        (Added, Bought) = ([], _before);
        return [id, .. added.Where(other => !TryAdd(other))];
    }
}
