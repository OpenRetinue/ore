// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics.Ragdolls;

/// <summary>Where the joint of a bone is driven, and how strongly.</summary>
/// <param name="Turn">How the bone is to be turned, relative to its parent.</param>
/// <param name="Strength">From 0, limp, to 1, with which it can hold a few times the weight that hangs from it.</param>
public readonly record struct JointDrive(Quaternion Turn, float Strength);
