// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Items;

/// <summary>One of the things that a click on an item in the pack can mean, see <see cref="ItemActions.Kinds"/>.</summary>
/// <param name="Name">One of <see cref="ItemActionNames"/>, or a name of the game.</param>
/// <param name="Find">What it would do for somebody with an item, or null if the item is not of this kind. One that is of this kind and cannot be used now gives an
/// action that says why.</param>
public sealed record ItemKind(string Name, Func<WorldView, EntityId, EntityId, ItemAction?> Find);
