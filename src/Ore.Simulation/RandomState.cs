// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation;

/// <summary>Where a <see cref="RandomNumbers"/> is in its sequence.</summary>
internal readonly record struct RandomState(ulong A, ulong B, ulong C, ulong D);
