// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Movement;

/// <summary>All these bodies were put where they are now. <see cref="BodyPut"/> tells each of them.</summary>
public readonly record struct BodiesPut(IReadOnlyList<BodyPlacement> Placements);
