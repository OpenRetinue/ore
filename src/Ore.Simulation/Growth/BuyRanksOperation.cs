// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Characters.Progression;
using Ore.Content;
using Ore.Simulation.Attributes;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Growth;

internal sealed class BuyRanksOperation(GameAttributes attributes, ListKind<OwnGrowth> state) : Operation<BuyRanks, RanksBought>
{
    private readonly GameAttributes _attributes = attributes;
    private readonly ListKind<OwnGrowth> _state = state;

    protected internal override bool IsOftenRefused => true;

    protected internal override void Describe(in BuyRanks request, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(request.Ranks);
        scope.AddTarget(request.Who);
        scope.AllowChange(request.Who, _state);
    }

    protected internal override Refusal? Check(in BuyRanks request, WorldView world)
    {
        if (!_attributes.Learns(world, request.Who))
        {
            return GainExperienceOperation.LearnsNothing;
        }
        ImmutableArray<RankProblem> problems = _attributes.GetPlan(world, request.Who).AddAll(request.Ranks);
        return problems.IsEmpty ? null : Refuse(problems[0]);
    }

    protected internal override RanksBought Resolve(in BuyRanks request, OperationRolls rolls) => new(request.Who, [.. request.Ranks]);

    protected internal override bool CanBeReplaced(in RanksBought outcome) => false;

    protected internal override void Apply(in BuyRanks request, in RanksBought outcome, OperationChanges changes)
    {
        List<OwnGrowth> all = [];
        changes.World.GetList(request.Who, _state, all);
        for (int index = 0; index < outcome.Ranks.Count; index++)
        {
            DefinitionId id = outcome.Ranks[index];
            OwnGrowth.Change(all, id, static own => own with { Bought = own.Bought + 1 });
        }
        changes.SetList<OwnGrowth>(request.Who, _state, [.. all]);
    }

    protected internal override void Tell(in BuyRanks request, in RanksBought outcome, OperationEvents events) => events.Tell(outcome);

    // Made only when buying ranks is refused.
    [IgnoreAllocation]
    private static Refusal Refuse(in RankProblem problem) => problem.Kind switch
    {
        RankProblemKind.Need => new("rank {Subject} of '{Of}' needs something else") { Kind = problem.About, Subject = problem.Rank, Of = problem.Of },
        RankProblemKind.Points => new("the next rank of '{Subject}' costs more '{Of}'")
        {
            Subject = problem.Of,
            Kind = new("growth:points"),
            Of = problem.About,
            Number = problem.Missing,
        },
        RankProblemKind.UnknownCost => new("what '{Subject}' costs in '{Of}' is no number") { Subject = problem.Of, Kind = new("growth:unknown_cost"), Of = problem.About },
        RankProblemKind.HighestRank => new("'{Of}' has its highest rank") { Kind = new("growth:highest_rank"), Of = problem.Of },
        _ => new("'{Of}' cannot be bought") { Kind = new("growth:unavailable"), Of = problem.Of },
    };
}
