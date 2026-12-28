// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>A body that stood has set out on a walk. It is told once the walk has found its way, so that
/// <see cref="WorldView.GetPathAhead"/> says where it leads, and after all bodies have moved. A walk that takes the place of another, or
/// gets another goal, does not tell it while the body goes on. A body that is steered tells nothing.</summary>
/// <param name="Body">Who walks.</param>
/// <param name="Walk">The use of the rule.</param>
public readonly record struct WalkBegan(EntityId Body, EntityId Walk);
