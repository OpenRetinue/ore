// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>What the runner asks about the item sets of the content.</summary>
internal interface IItemSets
{
    /// <summary>Whether the content has any.</summary>
    bool HasAny { get; }

    /// <summary>Marks the piece that lets the rules of its set act for its wearer. It goes into the record of the item, so that what those rules remember goes on in another world.</summary>
    FlagKind Carries { get; }

    /// <summary>Whether an item belongs to a set.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="item">The item.</param>
    /// <param name="set">The set.</param>
    /// <param name="piece">Which piece it is. Two items that are the same piece count once.</param>
    bool TryGetPiece(WorldView world, EntityId item, out DefinitionId set, out DefinitionId piece);

    /// <summary>Whether what gave a rule is a step of a set, by <see cref="Attach.GivenBy"/>.</summary>
    bool IsStep(DefinitionId giver);

    /// <summary>Whether a step counts with so many pieces.</summary>
    bool Counts(DefinitionId step, int pieces);
}
