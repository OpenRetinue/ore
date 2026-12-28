// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>An entity that is no rule was removed from the world, for whatever reason. Rules that watch it hear of it with
/// <see cref="IReactToWatched{TEvent}"/>, once its own rules have ended.</summary>
/// <param name="Entity">What was removed. It can be read until the next step begins.</param>
/// <param name="Name">Its name, or the default if it had none.</param>
/// <param name="With">What it went with, such as whoever held it, or the default if it was removed for itself.</param>
public readonly record struct Removed(EntityId Entity, DefinitionId Name, EntityId With);
