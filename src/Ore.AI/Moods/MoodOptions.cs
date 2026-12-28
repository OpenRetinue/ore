// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.AI.Moods;

/// <summary>What the game says about moods, for <see cref="MoodDefinition.FeltBy"/>.</summary>
public sealed record MoodOptions
{
    /// <summary>Whether somebody belongs to the party of a player, or null if nobody does.</summary>
    public Func<WorldView, EntityId, bool>? IsOfParty { get; init; }

    /// <summary>Whether a player controls one of the party now. When that changes, tell <see cref="GameMoods.ControlChanged"/>, or their mood ends only with the next event.</summary>
    public Func<WorldView, EntityId, bool>? IsControlled { get; init; }
}
