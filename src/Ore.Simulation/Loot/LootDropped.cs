// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Loot;

/// <summary>Items have come to lie on the ground: what somebody drops who died, what the command <c>drop_loot</c> draws, or what falls out of a chest with the rule
/// <see cref="Things.Spills"/>. It is told once for all of them, when they lie there, and not if there are none.</summary>
/// <remarks>Whoever they come from hears it with <see cref="Rules.IReactTo{TEvent}"/>, and whoever they are for as <see cref="Rules.AsSource"/>. The groups of both hear it as
/// <see cref="Rules.AsMember"/>, which says of which of the two they are the group.</remarks>
/// <param name="From">Who has died, or the thing that they come from.</param>
/// <param name="For">Who has killed, opened or broken it, or was named by the command, or the default for nobody.</param>
/// <param name="Items">The items, each pile once.</param>
public readonly record struct LootDropped(EntityId From, EntityId For, IReadOnlyList<EntityId> Items);
