// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Actors;

/// <summary>Asks for a dead actor to be brought back, through <see cref="Life.Revive"/>.</summary>
/// <param name="Target">Who comes back.</param>
/// <param name="Life">The life that it has then, above 0. It is raised to <see cref="LifeSettings.LeastLife"/> and is at most its full life. Rules that sleep while it is held count for
/// that, also if it is held as soon as it is back.</param>
/// <param name="Source">Who does it, if anyone.</param>
public readonly record struct Revive(EntityId Target, double Life, EntityId Source = default);
