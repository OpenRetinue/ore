// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Actors;

/// <summary>Asks for the death of an actor without harm, through <see cref="Life.Kill"/>.</summary>
/// <param name="Target">Who dies.</param>
/// <param name="Source">Who does it, if anyone.</param>
public readonly record struct Kill(EntityId Target, EntityId Source = default);
