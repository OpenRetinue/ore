// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Progression;
using Ore.Content;
using Ore.Simulation.Attributes;
using Ore.Simulation.State;

namespace Ore.Simulation.Growth;

/// <summary>Asks to buy ranks as a whole, through <see cref="GameAttributes.Buy"/>. It is refused if one of them cannot be bought.</summary>
/// <param name="Who">Who buys them.</param>
/// <param name="Ranks">One entry for each rank in the order in which they are bought, such as <see cref="RankPlan.Added"/>.</param>
public readonly record struct BuyRanks(EntityId Who, IReadOnlyList<DefinitionId> Ranks);

/// <summary>Somebody has bought ranks.</summary>
public readonly record struct RanksBought(EntityId Who, IReadOnlyList<DefinitionId> Ranks);
