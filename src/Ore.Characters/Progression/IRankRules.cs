// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Content;

namespace Ore.Characters.Progression;

/// <summary>What a game says about the skills and attributes of one character that have ranks. Each answer goes by the given
/// ranks instead of those that the character has bought, since some of them may only be planned. Ranks that an item lends are
/// not among them.</summary>
public interface IRankRules
{
    /// <summary>Asks several things that all go by the same ranks. A game for which it is dear to look at a character with other ranks does that once here.</summary>
    /// <param name="ranks">The ranks to go by, which each question names again.</param>
    /// <param name="ask">Asks them, of the rules that it gets.</param>
    /// <typeparam name="T">What comes of them.</typeparam>
    T Ask<T>(ImmutableDictionary<DefinitionId, int> ranks, Func<IRankRules, T> ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        return ask(this);
    }

    /// <summary>The highest rank, <see cref="int.MaxValue"/> for none, or 0 for what this character cannot have.</summary>
    int GetHighestRank(DefinitionId id, ImmutableDictionary<DefinitionId, int> ranks);

    /// <summary>What one rank costs, with each kind of points once. The ranks below it are not counted in.</summary>
    ImmutableArray<RankCost> GetCosts(DefinitionId id, int rank, ImmutableDictionary<DefinitionId, int> ranks);

    /// <summary>How many points the character has got so far, with those that are spent.</summary>
    int GetEarnedPoints(DefinitionId points, ImmutableDictionary<DefinitionId, int> ranks);

    /// <summary>The reasons of all needs of a rank that do not hold.</summary>
    /// <param name="id">The skill or attribute.</param>
    /// <param name="rank">The rank that is asked for.</param>
    /// <param name="ranks">The ranks to go by.</param>
    IEnumerable<DefinitionId> GetUnmetNeeds(DefinitionId id, int rank, ImmutableDictionary<DefinitionId, int> ranks);
}
