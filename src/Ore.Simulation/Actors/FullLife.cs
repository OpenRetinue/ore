// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Actors;

/// <summary>Asks for the most life that an actor can have. Rules contribute to it through
/// <see cref="IContribute{TQuestion}"/>.</summary>
/// <remarks>What a rule of a volume contributes only limits how much life is read there, and entering or leaving takes none. For a
/// bonus, let the volume attach a rule to whoever enters.</remarks>
public readonly record struct FullLife(EntityId Of);
