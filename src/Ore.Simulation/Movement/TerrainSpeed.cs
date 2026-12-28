// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Asks for the factor that the terrain under somebody puts on their speed, starting from <see cref="TerrainDefinition.Speed"/>. Rules contribute to it through
/// <see cref="IContribute{TQuestion}"/>, such as for boots that are made for a swamp. It is not asked on plain ground. 0 or less keeps somebody where they are.</summary>
/// <param name="Of">Who moves.</param>
/// <param name="Terrain">The terrain under them.</param>
public readonly record struct TerrainSpeed(EntityId Of, DefinitionId Terrain);
