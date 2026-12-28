// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Movement;

/// <summary>Somebody who moves by their own will in this step, as others see them.</summary>
/// <param name="IgnoresOthers">As the walk or the steering has it.</param>
/// <param name="Precedence">The higher of what the walk or the steering has and of <see cref="MovementOptions.PrecedenceOf"/>.</param>
internal readonly record struct WalkingBody(bool IgnoresOthers, int Precedence);
