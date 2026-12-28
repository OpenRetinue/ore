// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Volumes;

/// <summary>What is saved of a volume, besides whether it is off.</summary>
/// <param name="Shape">Its shape.</param>
/// <param name="Position">Where it is, unless somebody carries it.</param>
/// <param name="IsOnGround">Whether nobody who hovers is inside.</param>
/// <param name="IsByBody">Whether whoever touches it is inside.</param>
internal readonly record struct VolumeState(VolumeShape Shape, Vector3 Position, bool IsOnGround, bool IsByBody);
