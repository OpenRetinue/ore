// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Asks on every step how fast somebody moves by their own will, in metres per second. Rules contribute to it through
/// <see cref="IContribute{TQuestion}"/>. The factor of the terrain comes after it, see <see cref="TerrainSpeed"/>. With 0 or less a walk goes on and does not come forward.</summary>
/// <param name="Of">Who moves.</param>
/// <param name="Mover">The use of the rule that moves them, a <see cref="Walk"/> or a <see cref="Steer"/>.</param>
/// <param name="Base">The speed that this rule was given.</param>
public readonly record struct MoveSpeed(EntityId Of, EntityId Mover, float Base);
