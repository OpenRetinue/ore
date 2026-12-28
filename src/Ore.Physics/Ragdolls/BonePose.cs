// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics.Ragdolls;

/// <summary>Where a bone is and how it is turned.</summary>
public readonly record struct BonePose(Vector3 Position, Quaternion Orientation);
