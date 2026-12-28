// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Characters.Progression;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Attributes;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Growth;

/// <summary>Answers for one character what their attributes say about buying.</summary>
internal sealed class CharacterRanks(GameAttributes attributes, FactNames names, WorldView world, EntityId who, ImmutableDictionary<DefinitionId, int>? given = null) : IRankRules
{
    public T Ask<T>(ImmutableDictionary<DefinitionId, int> ranks, Func<IRankRules, T> ask) =>
        world.AsIf(attributes.AsIfBought(world, who, ranks), asked => ask(new CharacterRanks(attributes, names, asked, who, ranks)));

    public int GetHighestRank(DefinitionId id, ImmutableDictionary<DefinitionId, int> ranks) => attributes.Find(id)?.Buy switch
    {
        null => 0,
        _ when !attributes.Learns(world, who) => 0,
        { Most: null } => int.MaxValue,
        { Most: { } most } => Ask(ranks, asked => WholeNumber.Cut(most.Evaluate(Scope(asked, rank: null, readsBase: true)))),
    };

    public ImmutableArray<RankCost> GetCosts(DefinitionId id, int rank, ImmutableDictionary<DefinitionId, int> ranks) =>
        attributes.Find(id)?.Buy is { } buy
            ? Ask<ImmutableArray<RankCost>>(
                ranks, asked => [.. buy.Costs.Select(cost => new RankCost(new(cost.Key), CutCost(cost.Value.Evaluate(Scope(asked, rank, readsBase: true)))))])
            : [];

    public int GetEarnedPoints(DefinitionId points, ImmutableDictionary<DefinitionId, int> ranks) =>
        Ask(ranks, asked => WholeNumber.Cut(attributes.GetBase(asked, who, attributes[points])));

    public IEnumerable<DefinitionId> GetUnmetNeeds(DefinitionId id, int rank, ImmutableDictionary<DefinitionId, int> ranks) =>
        attributes.Find(id)?.Buy is { } buy
            ? Ask<DefinitionId[]>(
                ranks, asked => [.. buy.Needs.Where(need => !need.If.Holds(Scope(asked, rank, readsBase: false))).Select(static need => need.Reason)])
            : [];

    private static int? CutCost(float cost) => float.IsFinite(cost) ? WholeNumber.Cut(cost) : null;

    private FactScope Scope(WorldView asked, int? rank, bool readsBase) => new(names, asked, (FactNames.Owner, who)) { Rank = rank, ReadsBase = readsBase };

    private T Ask<T>(ImmutableDictionary<DefinitionId, int> ranks, Func<WorldView, T> ask) =>
        ranks == given ? ask(world) : world.AsIf(attributes.AsIfBought(world, who, ranks), ask);
}
