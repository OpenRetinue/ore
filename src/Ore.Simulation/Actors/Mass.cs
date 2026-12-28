// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Actors;

/// <summary>Asks for the mass of a body in kilograms, above 0, which tells what a <see cref="Strike.Push"/> does to it. Rules contribute
/// to it through <see cref="IContribute{TQuestion}"/>, such as armour. <see cref="Movement.MovementOptions.WeightOf"/> can read it too.
/// </summary>
public readonly record struct Mass(EntityId Of);
