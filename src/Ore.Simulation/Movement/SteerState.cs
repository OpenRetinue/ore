// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Movement;

/// <param name="IsRenewed">Whether a later <see cref="Steer"/> has changed where it goes. Until then its parameters count.</param>
/// <param name="Direction">As <see cref="Steer.Direction"/>.</param>
/// <param name="Speed">As <see cref="Steer.Speed"/>.</param>
internal readonly record struct SteerState(bool IsRenewed, float Direction, float Speed);
