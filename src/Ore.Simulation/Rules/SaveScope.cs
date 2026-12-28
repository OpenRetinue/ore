// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>What a save is taken of.</summary>
/// <param name="World">Reads the state.</param>
/// <param name="Party">Whom the save keeps apart from the world.</param>
public readonly record struct SaveScope(WorldView World, IReadOnlyList<EntityId> Party)
{
    /// <summary>Takes the facts that a load resets out of a <see cref="Definitions.ThingRecord"/>, or null if the game has none. Whatever puts such records into a save asks it.</summary>
    public FactResets? Resets { get; internal init; }
}
