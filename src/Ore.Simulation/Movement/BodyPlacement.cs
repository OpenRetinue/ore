// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Where a body is to stand.</summary>
/// <param name="Body">An entity with a body.</param>
/// <param name="Place">Where its lowest point comes.</param>
/// <param name="Facing">How it is to face, as in <see cref="Turning"/>, or null for as it does now.</param>
public readonly record struct BodyPlacement(EntityId Body, NavigationPlace Place, float? Facing = null);
