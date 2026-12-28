// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>Somebody or something may be hidden now or shown again, as <see cref="HidingRules.IsHidden"/> says, for whatever shows them.</summary>
public readonly record struct HiddenChanged(EntityId Who);
