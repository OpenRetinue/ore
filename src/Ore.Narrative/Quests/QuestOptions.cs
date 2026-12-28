// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Regions;

namespace Ore.Narrative.Quests;

/// <summary>What a game with quests decides.</summary>
public sealed record QuestOptions
{
    /// <summary>The folder of the quests.</summary>
    public string Folder { get; init; } = "quests";

    /// <summary>Gives the rewards. A game whose quests have none can leave it out.</summary>
    public GiveRewards? GiveRewards { get; init; }

    /// <summary>The roles that what an outcome does and <see cref="QuestTask.At"/> can name. A quest belongs to the world, so the game says who they are.</summary>
    public IReadOnlyList<QuestRole> Roles { get; init; } = [];

    /// <summary>The things of the levels and the arrivals that <see cref="QuestTask.At"/> can name besides the roles, or null for none.</summary>
    public NamedPlaces? Places { get; init; }
}
