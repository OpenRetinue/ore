// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Characters.Progression;
using Ore.Content;

namespace Ore.Characters.Tests.Progression;

[TestClass]
public sealed class RankPlanTests
{
    private static readonly DefinitionId Points = new("skill_points");
    private static readonly DefinitionId Cleave = new("cleave");
    private static readonly DefinitionId Thunder = new("thunder");
    private static readonly DefinitionId NeedsCleave = new("needs_cleave");
    private static readonly DefinitionId NeedsLevel = new("needs_level");

    private static readonly ImmutableDictionary<DefinitionId, int> Nothing = ImmutableDictionary<DefinitionId, int>.Empty;

    [TestMethod]
    public void PlannedRankCountsForTheNeedsOfAnother()
    {
        RankPlan plan = new(Nothing, new Rules());

        Assert.IsFalse(plan.TryAdd(Thunder));
        Assert.IsTrue(plan.TryAdd(Cleave));
        Assert.IsTrue(plan.TryAdd(Thunder));

        // The second rank of thunder needs the second one of cleave, so a count for each would not say the order.
        Assert.IsTrue(plan.TryAdd(Cleave));
        Assert.IsTrue(plan.TryAdd(Thunder));
        Assert.IsEmpty(new RankPlan(Nothing, new Rules()).AddAll(plan.Added));
    }

    [TestMethod]
    public void EveryReasonIsGiven()
    {
        RankPlan plan = new(Nothing, new Rules { Level = 0, Earned = 1 });

        Assert.AreSequenceEqual(
            [
                new RankProblem(Thunder, 1, RankProblemKind.Need, NeedsCleave),
                new RankProblem(Thunder, 1, RankProblemKind.Need, NeedsLevel),
                new RankProblem(Thunder, 1, RankProblemKind.Points, Points, 1),
            ],
            plan.GetProblems(Thunder));
    }

    [TestMethod]
    public void PurchaseThatFailsChangesNothing()
    {
        RankPlan plan = new(Nothing, new Rules { Earned = 4 });
        Assert.IsTrue(plan.TryAdd(Cleave));

        // Three points are left, for a thunder and one more cleave.
        ImmutableArray<RankProblem> problems = plan.AddAll([Thunder, Cleave, Cleave]);

        Assert.AreSequenceEqual([new RankProblem(Cleave, 3, RankProblemKind.Points, Points, 1)], problems);
        Assert.AreSequenceEqual([Cleave], plan.Added);
        Assert.AreEqual(1, plan.Bought[Cleave]);
        Assert.IsFalse(plan.Bought.ContainsKey(Thunder));
        Assert.AreEqual(3, plan.GetPointsLeft(Points));
    }

    [TestMethod]
    public void ARankThatMakesWhatWasBoughtDearerIsCheckedAgainstAllItCosts()
    {
        RankPlan plan = new(Nothing, new Rules { Earned = 3, ThunderCostsCleave = true });

        ImmutableArray<RankProblem> problems = plan.AddAll([Cleave, Thunder, Cleave]);

        Assert.AreSequenceEqual([new RankProblem(Cleave, 2, RankProblemKind.Points, Points, 1)], problems);
        Assert.AreEqual(3, plan.GetPointsLeft(Points));
    }

    [TestMethod]
    public void ARankIsRefusedAlsoForPointsThatItCostsOnlyOnceItIsBought()
    {
        RankPlan free = new(Nothing, new Rules { Earned = 0, CleaveCosts = static ranks => [new RankCost(Points, ranks.GetValueOrDefault(Cleave))] });
        Assert.AreSequenceEqual([new RankProblem(Cleave, 1, RankProblemKind.Points, Points, 1)], free.GetProblems(Cleave));

        RankPlan plan = new(Nothing, new Rules { Earned = 1, ThunderCostsCleave = true, CleaveCosts = static _ => [] });
        Assert.AreSequenceEqual([new RankProblem(Cleave, 2, RankProblemKind.Points, Points, 1)], plan.AddAll([Cleave, Thunder, Cleave]));
    }

    [TestMethod]
    public void ARankThatCostsNothingCanBeHadWhilePointsAreMissing() =>
        Assert.IsTrue(new RankPlan(Nothing.Add(Thunder, 1), new Rules { Earned = 0, CleaveCosts = static _ => [] }).TryAdd(Cleave));

    [TestMethod]
    public void WhatNeedsATakenBackRankGoesWithIt()
    {
        RankPlan plan = new(Nothing.Add(Cleave, 1), new Rules());
        Assert.IsEmpty(plan.AddAll([Thunder, Cleave, Thunder]));

        Assert.AreSequenceEqual([Cleave, Thunder], plan.TakeBack(Cleave));

        Assert.AreSequenceEqual([Thunder], plan.Added);
        Assert.AreEqual(1, plan.Bought[Cleave]);
        Assert.IsEmpty(plan.TakeBack(Cleave));
    }

    [TestMethod]
    public void LentRanksAreShownAndBlockNothing()
    {
        RankPlan plan = new(Nothing.Add(Cleave, 2), new Rules());

        RankPreview preview = plan.GetPreview(Cleave, lent: 2);

        Assert.AreEqual(4, preview.Now);
        Assert.AreEqual(5, preview.Next);
        Assert.IsEmpty(preview.Problems);
        Assert.IsTrue(plan.TryAdd(Cleave));
        Assert.IsNull(plan.GetPreview(Cleave, lent: 2).Next);
        Assert.AreEqual(RankProblemKind.HighestRank, plan.GetProblems(Cleave).Single().Kind);
    }

    [TestMethod]
    public void RankThatHasBecomeDearerStays()
    {
        RankPlan plan = new(Nothing.Add(Cleave, 3), new Rules { Earned = 2 });

        Assert.AreEqual(-1, plan.GetPointsLeft(Points));
        Assert.AreEqual(3, plan.Bought[Cleave]);
    }

    [TestMethod]
    public void UnknownSkillIsUnavailable()
    {
        RankPlan plan = new(Nothing, new Rules());

        Assert.IsFalse(plan.TryAdd(new DefinitionId("nonsense")));
        Assert.AreEqual(RankProblemKind.Unavailable, plan.GetProblems(new DefinitionId("nonsense")).Single().Kind);
    }

    /// <summary>Cleave costs a point, thunder two. A rank of thunder needs the same rank of cleave and a level.</summary>
    private sealed class Rules : IRankRules
    {
        public int Earned { get; init; } = 10;

        public int Level { get; init; } = 5;

        public bool ThunderCostsCleave { get; init; }

        public Func<ImmutableDictionary<DefinitionId, int>, ImmutableArray<RankCost>> CleaveCosts { get; init; } = static _ => [new RankCost(Points, 1)];

        public int GetHighestRank(DefinitionId id, ImmutableDictionary<DefinitionId, int> ranks) =>
            id == Cleave || id == Thunder ? 3 : 0;

        public ImmutableArray<RankCost> GetCosts(DefinitionId id, int rank, ImmutableDictionary<DefinitionId, int> ranks) =>
            id == Cleave ? CleaveCosts(ranks)
            : id == Thunder ? [new RankCost(Points, ThunderCostsCleave ? ranks.GetValueOrDefault(Cleave) : 2)]
            : [];

        public int GetEarnedPoints(DefinitionId points, ImmutableDictionary<DefinitionId, int> ranks) => Earned;

        public IEnumerable<DefinitionId> GetUnmetNeeds(
            DefinitionId id,
            int rank,
            ImmutableDictionary<DefinitionId, int> ranks)
        {
            if (id != Cleave && ranks.GetValueOrDefault(Cleave) < rank)
            {
                yield return NeedsCleave;
            }
            if (id == Thunder && Level < 1)
            {
                yield return NeedsLevel;
            }
        }
    }
}
