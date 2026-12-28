// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Movement;

/// <param name="HasFaced">Whether <see cref="Faced"/> was told.</param>
internal readonly record struct FaceState(bool HasFaced);
